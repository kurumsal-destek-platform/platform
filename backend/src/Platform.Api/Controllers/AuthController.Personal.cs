using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Platform.Domain;

namespace Platform.Api.Controllers;

// Okul / kişisel Microsoft hesabıyla giriş ve grup çalışma alanı (docs/CALISMA-ALANI.md)
//   intent=login  : hesabı varsa girer; yoksa arayüz "çalışma alanı aç / koda katıl" seçeneğini gösterir
//   intent=create : yeni grup çalışma alanı açar (kişi yönetici olur)
//   intent=join   : katılma koduyla bir arkadaşın çalışma alanına katılır
public partial class AuthController
{
    private PersonalMicrosoft Ms => HttpContext.RequestServices.GetRequiredService<PersonalMicrosoft>();
    private string MsRedirectUri => AuthTokens.FrontendUrl(_cfg, "/api/auth/microsoft/callback");

    [AllowAnonymous]
    [HttpGet("microsoft/status")]
    public IActionResult MicrosoftStatus() => Ok(new { enabled = Ms.Enabled, allowNewWorkspaces = Ms.Enabled && Ms.AllowNewWorkspaces, demo = Ms.Demo });

    [AllowAnonymous, EnableRateLimiting("auth")]
    [HttpGet("microsoft/start")]
    public async Task<IActionResult> MicrosoftStart(string intent = "login", string? workspace = null, string? code = null, bool remember = false)
    {
        IActionResult Fail(string why) => Redirect(AuthTokens.FrontendUrl(_cfg, $"/login?ms_error={why}"));
        if (!Ms.Enabled) return Fail("not_configured");
        if (intent is not ("login" or "create" or "join")) return Fail("intent");
        if (intent == "join" && PersonalMicrosoft.NormalizeJoinCode(code) is null) return Fail("bad_code");
        if (intent == "create" && !Ms.AllowNewWorkspaces) return Fail("workspaces_closed");
        Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectConfiguration? cfg = null;
        if (!Ms.Demo)
        {
            try { cfg = await Sso.DiscoverAsync(PersonalMicrosoft.Authority, HttpContext.RequestAborted); }
            catch (Exception) { return Fail("provider_unreachable"); }
        }

        var (verifier, challenge) = SsoService.Pkce();
        var name = string.IsNullOrWhiteSpace(workspace) ? null : Clean(workspace).Trim();
        if (name is { Length: > 80 }) name = name[..80];
        var st = new PersonalMicrosoft.State(intent, name, PersonalMicrosoft.NormalizeJoinCode(code), SessionCookies.NewSecret(), verifier,
            SessionCookies.NewSecret(), remember, DateTime.UtcNow.Add(PersonalMicrosoft.StateLife));
        Response.Cookies.Append(PersonalMicrosoft.StateCookie, Ms.Protect(st), new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps || _cfg.GetValue("Auth:SecureCookies", false), SameSite = SameSiteMode.Lax,
            Path = "/api/auth/microsoft", Expires = DateTimeOffset.UtcNow.Add(PersonalMicrosoft.StateLife), IsEssential = true,
        });
        // Deneme modunda Microsoft yerine arayüzdeki "deneme hesabı seç" ekranına gidilir
        if (Ms.Demo) return Redirect(AuthTokens.FrontendUrl(_cfg, $"/ms-demo?state={Uri.EscapeDataString(st.Csrf)}&intent={intent}"));
        return Redirect(Ms.AuthorizeUrl(cfg!.AuthorizationEndpoint, MsRedirectUri, st, challenge));
    }

    // Deneme modu: seçilen deneme hesabıyla, Microsoft'tan dönmüş gibi aynı kurallardan geçer.
    // Geliştirme ortamı dışında ya da gerçek kayıt varken bu uç yoktur (404).
    [AllowAnonymous, EnableRateLimiting("auth")]
    [HttpGet("microsoft/demo-callback")]
    public async Task<IActionResult> MicrosoftDemoCallback(string? state, string? email, string? name, string? kind)
    {
        if (!Ms.Demo) return NotFound();
        IActionResult Fail(string why) => Redirect(AuthTokens.FrontendUrl(_cfg, $"/login?ms_error={why}"));
        var st = Ms.Unprotect(Request.Cookies[PersonalMicrosoft.StateCookie]);
        Response.Cookies.Delete(PersonalMicrosoft.StateCookie, new CookieOptions { Path = "/api/auth/microsoft" });
        if (st is null || string.IsNullOrEmpty(state) || state != st.Csrf) return Fail("state");
        var id = PersonalMicrosoft.DemoIdentity(email, name, kind);
        if (id is null) return Fail("claims");
        return await CompleteMicrosoftAsync(st, id);
    }

    [AllowAnonymous]
    [HttpGet("microsoft/callback")]
    public async Task<IActionResult> MicrosoftCallback(string? code, string? state, string? error)
    {
        IActionResult Fail(string why) => Redirect(AuthTokens.FrontendUrl(_cfg, $"/login?ms_error={why}"));
        var st = Ms.Unprotect(Request.Cookies[PersonalMicrosoft.StateCookie]);
        Response.Cookies.Delete(PersonalMicrosoft.StateCookie, new CookieOptions { Path = "/api/auth/microsoft" });
        if (!string.IsNullOrEmpty(error)) return Fail(error == "access_denied" ? "cancelled" : "provider_error");
        if (st is null || string.IsNullOrEmpty(state) || state != st.Csrf || string.IsNullOrEmpty(code)) return Fail("state");
        if (!Ms.Configured) return Fail("not_configured");

        // Kodu jetona çevir ve doğrula (imza, hedef, süre, nonce, çok kiracılı yayıncı)
        var cfg = await Sso.DiscoverAsync(PersonalMicrosoft.Authority, HttpContext.RequestAborted);
        var form = new Dictionary<string, string>
        {
            ["client_id"] = Ms.ClientId!, ["client_secret"] = Ms.ClientSecret!, ["grant_type"] = "authorization_code", ["code"] = code,
            ["redirect_uri"] = MsRedirectUri, ["code_verifier"] = st.Verifier, ["scope"] = "openid profile email",
        };
        using var res = await HttpContext.RequestServices.GetRequiredService<IHttpClientFactory>().CreateClient()
            .PostAsync(cfg.TokenEndpoint, new FormUrlEncodedContent(form), HttpContext.RequestAborted);
        if (!res.IsSuccessStatusCode) return Fail("token");
        string? idToken;
        try { idToken = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("id_token").GetString(); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException) { return Fail("token"); }
        System.Security.Claims.ClaimsPrincipal principal;
        try
        {
            principal = new JwtSecurityTokenHandler { MapInboundClaims = false }
                .ValidateToken(idToken, PersonalMicrosoft.Validation(Ms.ClientId!, cfg.Issuer, cfg.SigningKeys), out _);
        }
        catch (Exception e) when (e is SecurityTokenException or ArgumentException) { return Fail("signature"); }
        if (principal.FindFirst("nonce")?.Value != st.Nonce) return Fail("nonce");
        var id = PersonalMicrosoft.IdentityOf(principal.Claims);
        if (id is null || id.Email is null) return Fail("claims");
        return await CompleteMicrosoftAsync(st, id);
    }

    // Doğrulanmış Microsoft kimliğiyle hesabı bul / bağla / aç ve oturumu başlat (gerçek ve deneme akışı ortak)
    private async Task<IActionResult> CompleteMicrosoftAsync(PersonalMicrosoft.State st, PersonalMicrosoft.Identity id)
    {
        IActionResult Fail(string why) => Redirect(AuthTokens.FrontendUrl(_cfg, $"/login?ms_error={why}"));

        // 1) Bu Microsoft kimliğiyle daha önce girmiş kullanıcı
        var user = await Db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.SsoSubject == id.Subject);
        if (user is null)
        {
            var byEmail = await Db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == id.Email);
            if (byEmail is not null)
            {
                // 2) Aynı e-postalı hesap var: sadece e-posta DOĞRULANMIŞSA ve hesap bir çalışma alanındaysa bağlanır.
                //    Şirket hesapları şirketin kendi girişini kullanır (şirket kuralları atlatılamasın).
                var kind = await Db.Tenants.Where(t => t.Id == byEmail.TenantId).Select(t => t.Kind).FirstAsync();
                if (kind != TenantKinds.Workspace) return Fail("company_account");
                if (!id.EmailVerified) return Fail("email_unverified");
                if (byEmail.SsoSubject is not null) return Fail("other_microsoft_account");
                user = byEmail;
                user.SsoSubject = id.Subject;
            }
            else if (st.Intent == "join")
            {
                // 3) Katılma koduyla bir çalışma alanına katıl
                var hash = PersonalMicrosoft.HashJoinCode(st.JoinCode!);
                var ws = await Db.Tenants.FirstOrDefaultAsync(t => t.JoinCodeHash == hash && t.Kind == TenantKinds.Workspace);
                if (ws is null) return Fail("bad_code");
                user = NewMsUser(ws.Id, id, Roles.Employee);
                Db.Users.Add(user);
            }
            else if (st.Intent == "create")
            {
                // 4) Yeni grup çalışma alanı: açan kişi yönetici olur
                if (!Ms.AllowNewWorkspaces) return Fail("workspaces_closed");
                var first = (id.Name ?? id.Email).Split(' ')[0];
                var ws = new Tenant { Name = st.Workspace ?? $"{first} çalışma alanı", Kind = TenantKinds.Workspace };
                Db.Tenants.Add(ws);
                user = NewMsUser(ws.Id, id, Roles.Admin);
                Db.Users.Add(user);
            }
            else return Fail("no_account");   // giriş denendi ama hesap yok: arayüz "aç / katıl" seçeneğini sunar
        }
        else if (st.Intent == "join") return Fail("already_member");

        if (!user.IsActive) return Fail("inactive");
        user.EmailConfirmed = true;
        user.LastLoginAt = DateTime.UtcNow;
        user.FailedLoginCount = 0;
        Db.AuditLogs.Add(new AuditLog
        {
            TenantId = user.TenantId, UserId = user.Id, UserName = user.FullName, Method = "GET", Path = "/api/auth/microsoft/callback",
            StatusCode = 200, Ip = HttpContext.Connection.RemoteIpAddress?.ToString(),
            Action = (st.Intent switch { "create" => "Çalışma alanı açtı (Microsoft)", "join" => "Çalışma alanına katıldı (Microsoft)", _ => "Giriş yaptı (Microsoft)" })
                + (Ms.Demo ? " [deneme]" : ""),
        });
        await Db.SaveChangesAsync();
        await SessionAsync(user, st.Remember);
        return Redirect(AuthTokens.FrontendUrl(_cfg, "/sso/complete"));
    }

    private static User NewMsUser(Guid tenantId, PersonalMicrosoft.Identity id, string role) => new()
    {
        TenantId = tenantId, Email = id.Email!, FullName = string.IsNullOrWhiteSpace(id.Name) ? id.Email! : id.Name.Trim(),
        Role = role, EmailConfirmed = true, SsoSubject = id.Subject, PasswordHash = "",
        Department = id.IsPersonalAccount ? null : id.Tid == PersonalMicrosoft.DemoSchoolTenant ? "Okul (deneme)" : "Okul",
    };
}
