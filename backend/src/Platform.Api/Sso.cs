using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Platform.Domain;

namespace Platform.Api;

// Kurumsal giriş: OpenID Connect "authorization code + PKCE" akışı. Microsoft Entra ID için yazıldı; aynı standart
// olduğundan Keycloak, Google Workspace gibi sağlayıcılarla da çalışır. Paket gerektirmez: JwtBearer'ın getirdiği
// Microsoft.IdentityModel kütüphaneleri (keşif belgesi, imza anahtarları, id_token doğrulama) kullanılır.
public record GroupRole(string Group, string Role);

public sealed class SsoService
{
    private static readonly ConcurrentDictionary<string, ConfigurationManager<OpenIdConnectConfiguration>> Discovery = new();
    private readonly IDataProtector _secret, _state;
    private readonly IHttpClientFactory _http;

    public const string StateCookie = "esenn_sso";
    public static readonly TimeSpan StateLife = TimeSpan.FromMinutes(10);

    public SsoService(IDataProtectionProvider dp, IHttpClientFactory http)
    {
        _secret = dp.CreateProtector("ESENN.Sso.ClientSecret.v1");
        _state = dp.CreateProtector("ESENN.Sso.State.v1");
        _http = http;
    }

    // ---- Gizli bilgi ----
    public string ProtectSecret(string s) => _secret.Protect(s);
    public string? UnprotectSecret(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        try { return _secret.Unprotect(s); } catch (CryptographicException) { return null; }
    }

    // ---- Kurallar (test edilebilir, saf) ----
    public static string[] Domains(string? csv) =>
        (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => d.TrimStart('@').ToLowerInvariant()).Where(d => d.Contains('.')).Distinct().ToArray();

    public static string? DomainOf(string? email)
    {
        var i = email?.LastIndexOf('@') ?? -1;
        return i < 1 ? null : email![(i + 1)..].Trim().ToLowerInvariant();
    }

    // "common" / "organizations" gibi çok kiracılı adresler her Microsoft hesabını kabul eder; firmaya özel dizin şart
    public static string? ValidateAuthority(string provider, string authority)
    {
        if (!Uri.TryCreate(authority, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return "Yetkili adresi https:// ile başlamalı.";
        if (provider == "entra")
        {
            if (!u.Host.Equals("login.microsoftonline.com", StringComparison.OrdinalIgnoreCase)) return "Entra ID için adres login.microsoftonline.com olmalı.";
            var seg = u.AbsolutePath.Trim('/').Split('/');
            if (seg.Length == 0 || seg[0] is "" or "common" or "organizations" or "consumers")
                return "Adreste şirketinizin dizin (tenant) kimliği olmalı: https://login.microsoftonline.com/<dizin-id>/v2.0";
        }
        return null;
    }

    public static string NormalizeAuthority(string authority) => authority.Trim().TrimEnd('/');

    // Grup → rol: birden çok grup eşleşirse en yetkili rol kazanır. Eşleşme yoksa null (rol değişmez).
    public static string? RoleFromGroups(IEnumerable<string> groups, IReadOnlyList<GroupRole> map)
    {
        var rank = new Dictionary<string, int> { [Roles.Employee] = 0, [Roles.Agent] = 1, [Roles.Manager] = 2, [Roles.Admin] = 3 };
        var set = groups.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return map.Where(m => set.Contains(m.Group) && rank.ContainsKey(m.Role)).OrderByDescending(m => rank[m.Role]).Select(m => m.Role).FirstOrDefault();
    }

    public static List<GroupRole> ParseMap(string? json)
    {
        try { return JsonSerializer.Deserialize<List<GroupRole>>(json ?? "[]", new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public static (string Verifier, string Challenge) Pkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        return (verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    public static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // id_token'dan kimlik bilgileri. E-posta: email → preferred_username → upn (Entra çoğunlukla UPN verir)
    public static (string? Subject, string? Email, string? Name, List<string> Groups) Identity(IEnumerable<Claim> claims)
    {
        var list = claims.ToList();
        string? C(params string[] types) => list.FirstOrDefault(c => types.Contains(c.Type) && !string.IsNullOrWhiteSpace(c.Value))?.Value;
        var email = C("email", "preferred_username", "upn", ClaimTypes.Email, ClaimTypes.Upn);
        return (C("oid", "http://schemas.microsoft.com/identity/claims/objectidentifier", "sub", ClaimTypes.NameIdentifier),
                email?.Contains('@') == true ? email.Trim().ToLowerInvariant() : null,
                C("name", ClaimTypes.Name),
                list.Where(c => c.Type is "groups" or "roles").Select(c => c.Value).ToList());
    }

    // ---- Akış ----
    public sealed record State(Guid TenantId, string Nonce, string Verifier, string Csrf, bool Remember, string? LoginHint, DateTime ExpiresAt);

    public string ProtectState(State s) => _state.Protect(JsonSerializer.Serialize(s));
    public State? UnprotectState(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        try
        {
            var s = JsonSerializer.Deserialize<State>(_state.Unprotect(raw));
            return s is not null && s.ExpiresAt > DateTime.UtcNow ? s : null;
        }
        catch (Exception e) when (e is CryptographicException or JsonException) { return null; }
    }

    public Task<OpenIdConnectConfiguration> DiscoverAsync(string authority, CancellationToken ct = default)
    {
        var a = NormalizeAuthority(authority);
        var mgr = Discovery.GetOrAdd(a, x => new ConfigurationManager<OpenIdConnectConfiguration>(
            $"{x}/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever(), new HttpDocumentRetriever { RequireHttps = true }));
        return mgr.GetConfigurationAsync(ct);
    }

    public static string AuthorizeUrl(OpenIdConnectConfiguration cfg, SsoConfig sso, string redirectUri, string state, string nonce, string challenge, string? loginHint)
    {
        var q = new Dictionary<string, string?>
        {
            ["client_id"] = sso.ClientId, ["response_type"] = "code", ["response_mode"] = "query", ["redirect_uri"] = redirectUri,
            ["scope"] = "openid profile email", ["state"] = state, ["nonce"] = nonce,
            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256",
            ["login_hint"] = loginHint, ["domain_hint"] = DomainOf(loginHint),
        };
        var qs = string.Join("&", q.Where(kv => !string.IsNullOrEmpty(kv.Value)).Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value!)}"));
        return $"{cfg.AuthorizationEndpoint}?{qs}";
    }

    // Kodu token'a çevirir ve id_token'ı doğrular (imza, yayıncı, hedef, süre, nonce)
    public async Task<(ClaimsPrincipal? Principal, string? Error)> RedeemAsync(SsoConfig sso, string code, string redirectUri, State st, CancellationToken ct = default)
    {
        var cfg = await DiscoverAsync(sso.Authority, ct);
        var form = new Dictionary<string, string>
        {
            ["client_id"] = sso.ClientId, ["grant_type"] = "authorization_code", ["code"] = code,
            ["redirect_uri"] = redirectUri, ["code_verifier"] = st.Verifier, ["scope"] = "openid profile email",
        };
        if (UnprotectSecret(sso.ClientSecret) is string secret) form["client_secret"] = secret;
        using var res = await _http.CreateClient().PostAsync(cfg.TokenEndpoint, new FormUrlEncodedContent(form), ct);
        var body = await res.Content.ReadAsStringAsync(ct);
        if (!res.IsSuccessStatusCode) return (null, "token");
        string? idToken;
        try { idToken = JsonDocument.Parse(body).RootElement.GetProperty("id_token").GetString(); }
        catch (Exception e) when (e is JsonException or KeyNotFoundException) { return (null, "token"); }
        if (string.IsNullOrEmpty(idToken)) return (null, "token");

        var p = new TokenValidationParameters
        {
            ValidateIssuer = true, ValidIssuer = cfg.Issuer,
            ValidateAudience = true, ValidAudience = sso.ClientId,
            ValidateLifetime = true, ClockSkew = TimeSpan.FromMinutes(2),
            ValidateIssuerSigningKey = true, IssuerSigningKeys = cfg.SigningKeys,
        };
        try
        {
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var principal = handler.ValidateToken(idToken, p, out _);
            if (principal.FindFirst("nonce")?.Value != st.Nonce) return (null, "nonce");
            return (principal, null);
        }
        catch (SecurityTokenException) { return (null, "signature"); }
        catch (ArgumentException) { return (null, "signature"); }
    }
}
