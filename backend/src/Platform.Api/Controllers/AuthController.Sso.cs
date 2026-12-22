using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;

namespace Platform.Api.Controllers;

// Kurumsal giriş (Microsoft ile giriş). Giriş ekranı önce e-postanın alan adını sorar; firma kurumsal giriş açtıysa
// kullanıcı Microsoft'a yönlenir, dönüşte oturum çerezleri açılır ve arayüze /sso/complete adresinden dönülür.
public partial class AuthController
{
    private SsoService Sso => HttpContext.RequestServices.GetRequiredService<SsoService>();
    private string SsoRedirectUri => AuthTokens.FrontendUrl(_cfg, "/api/auth/sso/callback");

    private async Task<SsoConfig?> SsoForEmailAsync(string? email)
    {
        var domain = SsoService.DomainOf(email);
        if (domain is null) return null;
        var all = await Db.SsoConfigs.IgnoreQueryFilters().Where(x => x.Enabled).ToListAsync();
        return all.FirstOrDefault(x => SsoService.Domains(x.AllowedDomains).Contains(domain));
    }

    [AllowAnonymous, EnableRateLimiting("auth")]
    [HttpGet("sso/discover")]
    public async Task<IActionResult> SsoDiscover(string email)
    {
        var sso = await SsoForEmailAsync(email);
        return Ok(new { sso = sso is not null, required = sso?.Required ?? false, provider = sso?.Provider });
    }

    [AllowAnonymous, EnableRateLimiting("auth")]
    [HttpGet("sso/start")]
    public async Task<IActionResult> SsoStart(string email, bool remember = false)
    {
        var sso = await SsoForEmailAsync(email);
        if (sso is null) return Redirect(AuthTokens.FrontendUrl(_cfg, "/login?sso_error=not_configured"));
        Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectConfiguration cfg;
        try { cfg = await Sso.DiscoverAsync(sso.Authority, HttpContext.RequestAborted); }
        catch (Exception) { return Redirect(AuthTokens.FrontendUrl(_cfg, "/login?sso_error=provider_unreachable")); }

        var (verifier, challenge) = SsoService.Pkce();
        var st = new SsoService.State(sso.TenantId, SessionCookies.NewSecret(), verifier, SessionCookies.NewSecret(), remember,
            email.Trim().ToLowerInvariant(), DateTime.UtcNow.Add(SsoService.StateLife));
        // Durum bilgisi tarayıcıda şifreli çerezde: dönüşte "bu tarayıcı başlattı mı?" kontrolü (oturum sabitleme / CSRF'e karşı).
        // SameSite=Lax: Microsoft'tan geri yönlenen istekte çerez gönderilsin.
        Response.Cookies.Append(SsoService.StateCookie, Sso.ProtectState(st), new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps || _cfg.GetValue("Auth:SecureCookies", false), SameSite = SameSiteMode.Lax,
            Path = "/api/auth/sso", Expires = DateTimeOffset.UtcNow.Add(SsoService.StateLife), IsEssential = true,
        });
        return Redirect(SsoService.AuthorizeUrl(cfg, sso, SsoRedirectUri, st.Csrf, st.Nonce, challenge, st.LoginHint));
    }

    [AllowAnonymous]
    [HttpGet("sso/callback")]
    public async Task<IActionResult> SsoCallback(string? code, string? state, string? error)
    {
        IActionResult Fail(string why) => Redirect(AuthTokens.FrontendUrl(_cfg, $"/login?sso_error={why}"));
        var st = Sso.UnprotectState(Request.Cookies[SsoService.StateCookie]);
        Response.Cookies.Delete(SsoService.StateCookie, new CookieOptions { Path = "/api/auth/sso" });
        if (!string.IsNullOrEmpty(error)) return Fail(error == "access_denied" ? "cancelled" : "provider_error");
        if (st is null || string.IsNullOrEmpty(state) || state != st.Csrf || string.IsNullOrEmpty(code)) return Fail("state");

        var sso = await Db.SsoConfigs.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.TenantId == st.TenantId && x.Enabled);
        if (sso is null) return Fail("not_configured");
        var (principal, err) = await Sso.RedeemAsync(sso, code, SsoRedirectUri, st, HttpContext.RequestAborted);
        if (principal is null) return Fail(err ?? "token");

        var (subject, email, name, groups) = SsoService.Identity(principal.Claims);
        if (subject is null || email is null) return Fail("claims");
        var domains = SsoService.Domains(sso.AllowedDomains);
        if (domains.Length > 0 && !domains.Contains(SsoService.DomainOf(email))) return Fail("domain");

        // Önce sağlayıcıdaki değişmez kimlikle, yoksa e-postayla eşleştir (e-posta değişse de hesap aynı kalır)
        var user = await Db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.TenantId == sso.TenantId && u.SsoSubject == subject)
                   ?? await Db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == email);
        if (user is not null && user.TenantId != sso.TenantId) return Fail("domain");
        var map = SsoService.ParseMap(sso.GroupRoleMap);
        var mapped = SsoService.RoleFromGroups(groups, map);
        if (user is null)
        {
            if (!sso.AutoProvision) return Fail("not_invited");
            user = new User
            {
                TenantId = sso.TenantId, Email = email, FullName = string.IsNullOrWhiteSpace(name) ? email : name.Trim(),
                Role = mapped ?? Roles.Employee, EmailConfirmed = true, SsoSubject = subject, PasswordHash = "",
            };
            Db.Users.Add(user);
        }
        else
        {
            if (!user.IsActive) return Fail("inactive");
            user.SsoSubject ??= subject;
            user.EmailConfirmed = true;
            // Grup eşlemesi tanımlıysa rol Microsoft'taki gruba göre güncellenir (eşleşme yoksa dokunulmaz)
            if (mapped is not null && mapped != user.Role) { user.Role = mapped; user.SecurityStamp = Guid.NewGuid().ToString("N"); }
        }
        user.LastLoginAt = DateTime.UtcNow;
        user.FailedLoginCount = 0;
        Db.AuditLogs.Add(new AuditLog
        {
            TenantId = user.TenantId, UserId = user.Id, UserName = user.FullName, Method = "GET", Path = "/api/auth/sso/callback",
            StatusCode = 200, Action = "Giriş yaptı (Microsoft)", Ip = HttpContext.Connection.RemoteIpAddress?.ToString(),
        });
        await Db.SaveChangesAsync();
        await SessionAsync(user, st.Remember);   // çerezli oturum; MFA kurumsal sağlayıcıda yapılır
        return Redirect(AuthTokens.FrontendUrl(_cfg, "/sso/complete"));
    }

    // Şirket kurumsal girişi zorunlu tuttuysa şifreyle giriş kapalı. Admin'ler hariç: sağlayıcı çökerse firma kilitlenmesin.
    private async Task<bool> PasswordLoginBlockedAsync(User user) =>
        user.Role != Roles.Admin && await Db.SsoConfigs.IgnoreQueryFilters().AnyAsync(x => x.TenantId == user.TenantId && x.Enabled && x.Required);
}
