using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record SsoSettingsRequest(bool Enabled, string? Provider, string? Authority, string? ClientId, string? ClientSecret,
    string? AllowedDomains, bool AutoProvision = true, bool Required = false, List<GroupRole>? GroupRoleMap = null);

// Admin > Ayarlar > Kimlik: Microsoft Entra ID (ya da başka OIDC) bağlantısı
[Route("api/admin/sso")]
public class SsoAdminController : ApiControllerBase
{
    private readonly SsoService _sso;
    private readonly IConfiguration _cfg;
    public SsoAdminController(AppDbContext db, SsoService sso, IConfiguration cfg) : base(db) { _sso = sso; _cfg = cfg; }

    private object Dto(SsoConfig? s) => new
    {
        enabled = s?.Enabled ?? false, provider = s?.Provider ?? "entra", authority = s?.Authority ?? "", clientId = s?.ClientId ?? "",
        hasSecret = !string.IsNullOrEmpty(s?.ClientSecret),   // gizli anahtar hiçbir zaman geri gönderilmez
        allowedDomains = s?.AllowedDomains ?? "", autoProvision = s?.AutoProvision ?? true, required = s?.Required ?? false,
        groupRoleMap = SsoService.ParseMap(s?.GroupRoleMap),
        // Entra'da uygulama kaydına yazılacak "Redirect URI"
        redirectUri = AuthTokens.FrontendUrl(_cfg, "/api/auth/sso/callback"),
    };

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        if (MyRole != Roles.Admin) return Forbidden("Kurumsal giriş ayarlarını sadece Admin görebilir.");
        return Ok(Dto(await Db.SsoConfigs.FirstOrDefaultAsync()));
    }

    [HttpPut]
    public async Task<IActionResult> Save(SsoSettingsRequest req)
    {
        if (MyRole != Roles.Admin) return Forbidden("Kurumsal giriş ayarlarını sadece Admin değiştirebilir.");
        var s = await Db.SsoConfigs.FirstOrDefaultAsync();
        if (s is null) { s = new SsoConfig { TenantId = Db.CurrentTenantId!.Value }; Db.SsoConfigs.Add(s); }

        var provider = req.Provider is "oidc" ? "oidc" : "entra";
        var authority = SsoService.NormalizeAuthority(req.Authority ?? "");
        var domains = SsoService.Domains(req.AllowedDomains);
        if (req.Enabled)
        {
            if (SsoService.ValidateAuthority(provider, authority) is string ae) return BadRequest(new { message = ae });
            if (string.IsNullOrWhiteSpace(req.ClientId)) return BadRequest(new { message = "Uygulama (client) kimliği gerekli." });
            if (domains.Length == 0) return BadRequest(new { message = "En az bir şirket alan adı girin (örn. anka.com)." });
            if (string.IsNullOrEmpty(req.ClientSecret) && string.IsNullOrEmpty(s.ClientSecret))
                return BadRequest(new { message = "İstemci gizli anahtarı (client secret) gerekli." });
        }
        // Aynı alan adı iki firmada olamaz: giriş ekranı e-postadan firmayı bulur
        // Diğer firmalara bakmak için açık sistem kapsamı (RLS, docs/RLS.md); dışarıya sadece çakışan alan adı döner
        var others = await Db.AsSystemAsync(() => Db.SsoConfigs.IgnoreQueryFilters().Where(x => x.TenantId != s.TenantId && x.Enabled).Select(x => x.AllowedDomains).ToListAsync());
        var taken = others.SelectMany(SsoService.Domains).Intersect(domains).FirstOrDefault();
        if (taken is not null) return Conflict(new { message = $"{taken} alan adı başka bir firmada kayıtlı." });
        // Not: zorunlu modda Admin'ler şifreyle girebilir (sağlayıcı çökerse firma kilitlenmesin)
        var map = (req.GroupRoleMap ?? new()).Where(m => !string.IsNullOrWhiteSpace(m.Group)).ToList();
        if (map.Any(m => m.Role is not (Roles.Employee or Roles.Agent or Roles.Manager or Roles.Admin)))
            return BadRequest(new { message = "Grup eşlemesinde geçersiz rol var." });

        s.Enabled = req.Enabled;
        s.Provider = provider;
        s.Authority = authority;
        s.ClientId = (req.ClientId ?? "").Trim();
        if (!string.IsNullOrEmpty(req.ClientSecret)) s.ClientSecret = _sso.ProtectSecret(req.ClientSecret.Trim());
        s.AllowedDomains = string.Join(",", domains);
        s.AutoProvision = req.AutoProvision;
        s.Required = req.Enabled && req.Required;
        s.GroupRoleMap = RequestForms.ToJson(map.Select(m => new GroupRole(m.Group.Trim(), m.Role)).ToList());
        s.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        return Ok(Dto(s));
    }

    // "Bağlantıyı test et": sağlayıcının keşif belgesine ulaşılabiliyor mu, adresler doğru mu
    [HttpPost("test")]
    public async Task<IActionResult> Test()
    {
        if (MyRole != Roles.Admin) return Forbidden("Sadece Admin.");
        var s = await Db.SsoConfigs.FirstOrDefaultAsync();
        if (s is null || string.IsNullOrEmpty(s.Authority)) return BadRequest(new { message = "Önce ayarları kaydedin." });
        try
        {
            var cfg = await _sso.DiscoverAsync(s.Authority, HttpContext.RequestAborted);
            return Ok(new
            {
                ok = true, issuer = cfg.Issuer, authorizationEndpoint = cfg.AuthorizationEndpoint, signingKeys = cfg.SigningKeys.Count,
                secretReadable = _sso.UnprotectSecret(s.ClientSecret) is not null,
            });
        }
        catch (Exception e)
        {
            return Ok(new { ok = false, message = $"Sağlayıcıya ulaşılamadı: {e.GetBaseException().Message}" });
        }
    }
}
