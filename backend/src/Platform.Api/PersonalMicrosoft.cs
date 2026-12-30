using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.Tokens;

namespace Platform.Api;

// Okul / kişisel Microsoft hesabıyla giriş (docs/CALISMA-ALANI.md). Şirket kurmadan, öğrenciler okul (Entra ID) ya da
// kişisel (outlook.com, hotmail) hesaplarıyla girip grup çalışma alanı açar veya katılma koduyla birine katılır.
//
// Kurumsal girişten farkı: tek bir firmanın Entra kiracısına değil, "common" adrese gider; her Microsoft kiracısından
// gelen jeton kabul edilir. Bu yüzden doğrulama daha dikkatli yapılır:
//  - Yayıncı (iss) şablonla karşılaştırılır: https://login.microsoftonline.com/{tid}/v2.0, {tid} jetonun kendi tid'i
//  - Hesap kimliği e-posta DEĞİL, (tid, oid) çiftidir: "ms:{tid}:{oid}"
//  - E-posta, sadece doğrulanmışsa (kişisel Microsoft hesabı ya da Microsoft'un "alan adı sahibi doğrulandı" xms_edov
//    işareti) mevcut bir hesaba bağlamak için kullanılır. Doğrulanmamış e-postayla eşleştirme, başka bir kiracıda
//    sahte e-posta tanımlayarak hesap ele geçirme açığına (nOAuth) yol açar.
public sealed class PersonalMicrosoft
{
    public const string Authority = "https://login.microsoftonline.com/common/v2.0";
    public const string ConsumersTenant = "9188040d-6c67-4c5b-b112-36a304b66dad";   // kişisel Microsoft hesaplarının kiracısı
    public const string StateCookie = "esenn_ms";
    public static readonly TimeSpan StateLife = TimeSpan.FromMinutes(10);

    private readonly IConfiguration _cfg;
    private readonly IDataProtector _state;
    private readonly bool _isDevelopment;
    public PersonalMicrosoft(IConfiguration cfg, IDataProtectionProvider dp, IHostEnvironment? env = null)
    {
        _cfg = cfg; _state = dp.CreateProtector("esenn.personal-ms.state.v1"); _isDevelopment = env?.IsDevelopment() == true;
    }

    public string? ClientId => _cfg["PersonalMicrosoft:ClientId"] is { Length: > 0 } v ? v : null;
    public string? ClientSecret => _cfg["PersonalMicrosoft:ClientSecret"] is { Length: > 0 } v ? v : null;
    public bool Configured => ClientId is not null && ClientSecret is not null;

    // Deneme modu: Entra uygulama kaydı olmadan akışın tamamını yerelde denemek için. Microsoft'a gidilmez; arayüzdeki
    // "deneme hesabı seç" ekranı Microsoft'un yerini tutar. SADECE geliştirme ortamında ve gerçek kayıt yokken açılır;
    // canlıda (Production) ayar ne olursa olsun kapalıdır.
    public bool Demo => _isDevelopment && !Configured && _cfg.GetValue("PersonalMicrosoft:Demo", true);
    public bool Enabled => Configured || Demo;

    // Deneme hesabı: okul hesapları sabit bir sahte kiracıdan, kişisel hesaplar Microsoft'un kişisel kiracısından gelir.
    // Aynı e-posta her seferinde aynı kimliği (oid) alır, yani tekrar giriş gerçek akıştaki gibi çalışır.
    public const string DemoSchoolTenant = "00000000-0000-4000-8000-00000000e5e1";
    public static Identity? DemoIdentity(string? email, string? name, string? kind)
    {
        email = email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email) || email.Length > 200 || !System.Text.RegularExpressions.Regex.IsMatch(email, @"^[^\s@]+@[^\s@]+\.[^\s@]+$")) return null;
        var personal = kind == "personal";
        var tid = personal ? ConsumersTenant : DemoSchoolTenant;
        var oid = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("esenn-demo|" + email))[..16]).ToString("D");
        var verified = kind != "school_unverified";
        var display = string.IsNullOrWhiteSpace(name) ? null : name.Trim()[..Math.Min(name.Trim().Length, 80)];
        return new Identity($"ms:{tid}:{oid}", tid, oid, email, verified, display, personal);
    }
    public bool AllowNewWorkspaces => _cfg.GetValue("PersonalMicrosoft:AllowNewWorkspaces", true);

    public sealed record State(string Intent, string? Workspace, string? JoinCode, string Nonce, string Verifier, string Csrf, bool Remember, DateTime ExpiresAt);

    public string Protect(State s) => _state.Protect(JsonSerializer.Serialize(s));
    public State? Unprotect(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        try
        {
            var s = JsonSerializer.Deserialize<State>(_state.Unprotect(raw));
            return s is not null && s.ExpiresAt > DateTime.UtcNow ? s : null;
        }
        catch (Exception e) when (e is CryptographicException or JsonException) { return null; }
    }

    // ---- Çok kiracılı yayıncı doğrulaması
    // Microsoft'un "common" belgesindeki yayıncı bir şablondur: https://login.microsoftonline.com/{tenantid}/v2.0
    public static bool IssuerMatches(string issuerTemplate, string? issuer, string? tid)
    {
        if (string.IsNullOrEmpty(issuer) || !Guid.TryParse(tid, out var t)) return false;
        return string.Equals(issuer, issuerTemplate.Replace("{tenantid}", t.ToString("D")), StringComparison.Ordinal);
    }

    public sealed record Identity(string Subject, string Tid, string Oid, string? Email, bool EmailVerified, string? Name, bool IsPersonalAccount);

    public static Identity? IdentityOf(IEnumerable<Claim> claims)
    {
        var list = claims.ToList();
        string? C(params string[] types) => list.FirstOrDefault(c => types.Contains(c.Type) && !string.IsNullOrWhiteSpace(c.Value))?.Value;
        var tid = C("tid");
        var oid = C("oid", "sub");
        if (!Guid.TryParse(tid, out var t) || string.IsNullOrEmpty(oid)) return null;
        var personal = t.ToString("D") == ConsumersTenant;
        var email = C("email", "preferred_username", "upn");
        email = email?.Contains('@') == true ? email.Trim().ToLowerInvariant() : null;
        // Kişisel hesapların e-postası Microsoft tarafından doğrulanmıştır; kurum hesaplarında yalnızca xms_edov=true ise
        var edov = C("xms_edov");
        var verified = email is not null && (personal || string.Equals(edov, "true", StringComparison.OrdinalIgnoreCase) || edov == "1");
        return new Identity($"ms:{t:D}:{oid}", t.ToString("D"), oid, email, verified, C("name"), personal);
    }

    public string AuthorizeUrl(string authorizationEndpoint, string redirectUri, State st, string challenge) =>
        $"{authorizationEndpoint}?" + string.Join("&", new Dictionary<string, string?>
        {
            ["client_id"] = ClientId, ["response_type"] = "code", ["response_mode"] = "query", ["redirect_uri"] = redirectUri,
            ["scope"] = "openid profile email", ["state"] = st.Csrf, ["nonce"] = st.Nonce, ["prompt"] = "select_account",
            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256",
        }.Where(kv => kv.Value is not null).Select(kv => $"{kv.Key}={Uri.EscapeDataString(kv.Value!)}"));

    public static TokenValidationParameters Validation(string clientId, string issuerTemplate, IEnumerable<SecurityKey> keys) => new()
    {
        ValidateAudience = true, ValidAudience = clientId,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromMinutes(2),
        ValidateIssuerSigningKey = true, IssuerSigningKeys = keys,
        ValidateIssuer = true,
        IssuerValidator = (issuer, token, _) =>
        {
            var tid = (token as JwtSecurityToken)?.Claims.FirstOrDefault(c => c.Type == "tid")?.Value;
            return IssuerMatches(issuerTemplate, issuer, tid) ? issuer : throw new SecurityTokenInvalidIssuerException("Yayıncı jetonun kiracısıyla eşleşmiyor.");
        },
    };

    // ---- Katılma kodu: ESN-XXXX-XXXX (Crockford base32, karışan harfler yok), veritabanında sadece özeti
    private const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public static string NewJoinCode()
    {
        var b = RandomNumberGenerator.GetBytes(8);
        var chars = b.Select(x => Alphabet[x % 32]).ToArray();
        return $"ESN-{new string(chars, 0, 4)}-{new string(chars, 4, 4)}";
    }

    public static string? NormalizeJoinCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var c = new string(code.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray()).Replace('O', '0').Replace('I', '1').Replace('L', '1');
        if (c.StartsWith("ESN")) c = c[3..];
        return c.Length == 8 && c.All(Alphabet.Contains) ? c : null;
    }

    public static string HashJoinCode(string normalized) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("esenn-join|" + normalized))).ToLowerInvariant();
}
