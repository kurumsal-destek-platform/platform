using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Çerezli oturum. Tarayıcıda JavaScript'in OKUYAMADIĞI üç çerez:
//   esenn_at   kısa ömürlü erişim token'ı (15 dk), HttpOnly — sayfada bir XSS olsa bile çalınamaz
//   esenn_rt   yenileme anahtarı, HttpOnly, sadece /api/auth yoluna gider; her kullanımda değişir
// ve JavaScript'in okuduğu bir çerez:
//   esenn_csrf başka sitenin form göndermesine karşı (double-submit): değiştiren isteklerde X-CSRF-Token başlığıyla eşleşmeli
public static class SessionCookies
{
    public const string Access = "esenn_at", Refresh = "esenn_rt", Csrf = "esenn_csrf", CsrfHeader = "X-CSRF-Token";
    public static readonly TimeSpan AccessLife = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RememberLife = TimeSpan.FromDays(7), SessionLife = TimeSpan.FromHours(12);
    // İki sekme aynı anda yenilerse ikincisi eski anahtarla gelir; bu kısa sürede "çalıntı" sayılmaz
    public static readonly TimeSpan RaceGrace = TimeSpan.FromSeconds(30);

    public static string NewSecret() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static string Hash(string raw) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));

    private static bool Secure(HttpContext ctx) => ctx.Request.IsHttps || ctx.RequestServices.GetRequiredService<IConfiguration>().GetValue("Auth:SecureCookies", false);

    private static CookieOptions Opt(HttpContext ctx, bool httpOnly, string path, DateTimeOffset? expires) => new()
    {
        HttpOnly = httpOnly, Secure = Secure(ctx), SameSite = SameSiteMode.Strict, Path = path, Expires = expires, IsEssential = true,
    };

    public static void SetAccess(HttpContext ctx, string jwt) =>
        ctx.Response.Cookies.Append(Access, jwt, Opt(ctx, true, "/", DateTimeOffset.UtcNow.Add(AccessLife)));

    // "Beni hatırla" yoksa tarayıcı kapanınca silinen oturum çerezi
    public static void SetRefresh(HttpContext ctx, string raw, string csrf, UserSession s)
    {
        DateTimeOffset? exp = s.Remember ? new DateTimeOffset(s.ExpiresAt, TimeSpan.Zero) : null;
        ctx.Response.Cookies.Append(Refresh, raw, Opt(ctx, true, "/api/auth", exp));
        ctx.Response.Cookies.Append(Csrf, csrf, Opt(ctx, false, "/", exp));
    }

    public static void Clear(HttpContext ctx)
    {
        ctx.Response.Cookies.Delete(Access, Opt(ctx, true, "/", null));
        ctx.Response.Cookies.Delete(Refresh, Opt(ctx, true, "/api/auth", null));
        ctx.Response.Cookies.Delete(Csrf, Opt(ctx, false, "/", null));
    }

    public static string Device(string? ua)
    {
        ua ??= "";
        var os = ua.Contains("Windows") ? "Windows" : ua.Contains("iPhone") ? "iPhone" : ua.Contains("iPad") ? "iPad"
            : ua.Contains("Android") ? "Android" : ua.Contains("Mac OS") ? "Mac" : ua.Contains("Linux") ? "Linux" : "Bilinmeyen cihaz";
        var br = ua.Contains("Edg/") ? "Edge" : ua.Contains("OPR/") ? "Opera" : ua.Contains("Firefox/") ? "Firefox"
            : ua.Contains("Chrome/") ? "Chrome" : ua.Contains("Safari/") ? "Safari" : ua.Length > 0 ? "Uygulama" : "";
        return br.Length > 0 ? $"{br} · {os}" : os;
    }
}

public static class SessionService
{
    public enum RefreshOutcome { Rotated, RaceRetry, Invalid, Reused }

    public static async Task<(UserSession Session, string Raw)> OpenAsync(AppDbContext db, HttpContext ctx, User user, bool remember)
    {
        // Süresi dolmuş/kapanmış eski kayıtları temizle (tablo şişmesin)
        var cutoff = DateTime.UtcNow.AddDays(-30);
        await db.UserSessions.Where(x => x.UserId == user.Id && (x.ExpiresAt < DateTime.UtcNow || x.RevokedAt < cutoff)).ExecuteDeleteAsync();
        var raw = SessionCookies.NewSecret();
        var ua = ctx.Request.Headers.UserAgent.ToString();
        var s = new UserSession
        {
            UserId = user.Id, TenantId = user.TenantId, CurrentHash = SessionCookies.Hash(raw), Stamp = user.SecurityStamp,
            Remember = remember, UserAgent = ua.Length > 300 ? ua[..300] : ua, Ip = ctx.Connection.RemoteIpAddress?.ToString(),
            ExpiresAt = DateTime.UtcNow.Add(remember ? SessionCookies.RememberLife : SessionCookies.SessionLife),
        };
        db.UserSessions.Add(s);
        return (s, raw);
    }

    // Yenileme anahtarını doğrular ve döndürür. Çalıntı tespiti: önceki (artık geçersiz) anahtar yeniden gelirse
    // oturum kapanır ve kullanıcının bütün oturumları düşürülür (SecurityStamp değişir).
    public static async Task<(RefreshOutcome Outcome, UserSession? Session, User? User, string? NewRaw)> RefreshAsync(AppDbContext db, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return (RefreshOutcome.Invalid, null, null, null);
        var h = SessionCookies.Hash(raw);
        var now = DateTime.UtcNow;
        var s = await db.UserSessions.FirstOrDefaultAsync(x => x.CurrentHash == h);
        if (s is null)
        {
            var old = await db.UserSessions.FirstOrDefaultAsync(x => x.PreviousHash == h);
            if (old is null) return (RefreshOutcome.Invalid, null, null, null);
            if (old.RevokedAt is null && old.RotatedAt > now - SessionCookies.RaceGrace)
            {
                var u = await db.Users.IgnoreQueryFilters().FirstAsync(x => x.Id == old.UserId);
                return (RefreshOutcome.RaceRetry, old, u, null);
            }
            // Eski anahtar geç geldi: biri kopyalamış. Bu kullanıcının her yerdeki oturumu kapanır.
            var victim = await db.Users.IgnoreQueryFilters().FirstAsync(x => x.Id == old.UserId);
            victim.SecurityStamp = Guid.NewGuid().ToString("N");
            await db.UserSessions.Where(x => x.UserId == old.UserId && x.RevokedAt == null)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.RevokedAt, now).SetProperty(x => x.RevokedReason, "Yenileme anahtarı tekrar kullanıldı"));
            await db.SaveChangesAsync();
            return (RefreshOutcome.Reused, old, victim, null);
        }
        var user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == s.UserId);
        if (s.RevokedAt is not null || s.ExpiresAt <= now || user is null || !user.IsActive || user.SecurityStamp != s.Stamp)
            return (RefreshOutcome.Invalid, s, user, null);

        var fresh = SessionCookies.NewSecret();
        s.PreviousHash = s.CurrentHash;
        s.CurrentHash = SessionCookies.Hash(fresh);
        s.RotatedAt = now;
        s.LastUsedAt = now;
        return (RefreshOutcome.Rotated, s, user, fresh);
    }
}

// Çerezle giriş yapılmış bir tarayıcıda başka bir site, kullanıcı adına istek gönderemesin (CSRF).
// Değiştiren (POST/PUT/PATCH/DELETE) her istekte X-CSRF-Token başlığı, JavaScript'in okuyabildiği esenn_csrf
// çereziyle aynı olmalı. Başka site o çerezi okuyamadığı için başlığı da yazamaz. Authorization başlığıyla gelen
// istekler (eski istemci, Swagger, testler) zaten CSRF'e açık değildir; denetlenmez.
public static class CsrfProtection
{
    private static readonly string[] Open =
    {
        "/api/auth/login", "/api/auth/login/mfa", "/api/auth/register", "/api/auth/verify-email", "/api/auth/resend-verification",
        "/api/auth/forgot-password", "/api/auth/check-token", "/api/auth/set-password", "/api/inbound/email",
    };

    public static bool Required(HttpRequest r)
    {
        if (HttpMethods.IsGet(r.Method) || HttpMethods.IsHead(r.Method) || HttpMethods.IsOptions(r.Method)) return false;
        if (!r.Path.StartsWithSegments("/api")) return false;
        if (!string.IsNullOrEmpty(r.Headers.Authorization)) return false;
        if (!r.Cookies.ContainsKey(SessionCookies.Access) && !r.Cookies.ContainsKey(SessionCookies.Refresh)) return false;
        var p = r.Path.Value ?? "";
        return !Open.Any(o => p.Equals(o, StringComparison.OrdinalIgnoreCase));
    }

    public static bool Valid(HttpRequest r)
    {
        var cookie = r.Cookies[SessionCookies.Csrf];
        var header = r.Headers[SessionCookies.CsrfHeader].ToString();
        return !string.IsNullOrEmpty(cookie) && !string.IsNullOrEmpty(header) &&
               CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(cookie), Encoding.UTF8.GetBytes(header));
    }

    public static IApplicationBuilder UseCsrfProtection(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        if (Required(ctx.Request) && !Valid(ctx.Request))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new { message = "Güvenlik doğrulaması başarısız. Sayfayı yenileyip tekrar deneyin.", code = "csrf" });
            return;
        }
        await next();
    });
}
