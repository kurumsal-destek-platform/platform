using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Platform.Api.Controllers;

// Çerezli oturum: yenileme, çıkış, açık oturumlar (cihazlar) listesi
public partial class AuthController
{
    // Erişim çerezi 15 dakikada dolar; arayüz 401 alınca bunu çağırır. Yenileme anahtarı her seferinde değişir.
    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        var (outcome, session, user, fresh) = await SessionService.RefreshAsync(Db, Request.Cookies[SessionCookies.Refresh]);
        switch (outcome)
        {
            case SessionService.RefreshOutcome.Rotated:
                SessionCookies.SetAccess(HttpContext, TokenService.Create(user!, _jwt, session!.Remember, session.Id, SessionCookies.AccessLife));
                SessionCookies.SetRefresh(HttpContext, fresh!, Request.Cookies[SessionCookies.Csrf] ?? SessionCookies.NewSecret(), session);
                await Db.SaveChangesAsync();
                return Ok(new { expiresIn = (int)SessionCookies.AccessLife.TotalSeconds });
            case SessionService.RefreshOutcome.RaceRetry:
                // Başka sekme az önce yeniledi; tarayıcıdaki yenileme çerezi zaten yeni. Sadece erişim çerezi verilir.
                SessionCookies.SetAccess(HttpContext, TokenService.Create(user!, _jwt, session!.Remember, session.Id, SessionCookies.AccessLife));
                return Ok(new { expiresIn = (int)SessionCookies.AccessLife.TotalSeconds });
            case SessionService.RefreshOutcome.Reused:
                SessionCookies.Clear(HttpContext);
                if (user is not null)
                    Events.Notify(Db, user.TenantId, user.Id, Guid.Empty, "Oturumlarınız güvenlik nedeniyle kapatıldı",
                        "Eski bir oturum anahtarı yeniden kullanıldı. Şifrenizi değiştirmeniz önerilir.", "/profile");
                await Db.SaveChangesAsync();
                return Unauthorized(new { message = "Güvenlik nedeniyle tüm oturumlarınız kapatıldı. Lütfen yeniden giriş yapın.", code = "session_reused" });
            default:
                SessionCookies.Clear(HttpContext);
                return Unauthorized(new { message = "Oturumunuzun süresi doldu. Lütfen yeniden giriş yapın.", code = "session_expired" });
        }
    }

    // Bu cihazdan çıkış: oturum kaydı kapanır, çerezler silinir (oturum zaten bitmişse de hata vermez)
    [AllowAnonymous]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        var raw = Request.Cookies[SessionCookies.Refresh];
        Guid? sid = Guid.TryParse(User.FindFirst("sid")?.Value, out var g) ? g : null;
        var hash = string.IsNullOrEmpty(raw) ? null : SessionCookies.Hash(raw);
        var s = await Db.UserSessions.FirstOrDefaultAsync(x => (hash != null && x.CurrentHash == hash) || (sid != null && x.Id == sid));
        if (s is not null && s.RevokedAt is null) { s.RevokedAt = DateTime.UtcNow; s.RevokedReason = "Çıkış yapıldı"; await Db.SaveChangesAsync(); }
        SessionCookies.Clear(HttpContext);
        return NoContent();
    }

    // Profil > Güvenlik: "Açık oturumlar" — hangi cihazdan, ne zaman; bilmediğiniz bir cihazı kapatabilirsiniz
    [HttpGet("sessions")]
    public async Task<IActionResult> Sessions()
    {
        Guid? current = Guid.TryParse(User.FindFirst("sid")?.Value, out var g) ? g : null;
        var now = DateTime.UtcNow;
        var list = await Db.UserSessions.Where(x => x.UserId == Me && x.RevokedAt == null && x.ExpiresAt > now)
            .OrderByDescending(x => x.LastUsedAt).ToListAsync();
        return Ok(list.Select(x => new
        {
            x.Id, device = SessionCookies.Device(x.UserAgent), x.Ip, x.CreatedAt, x.LastUsedAt, x.ExpiresAt, x.Remember,
            current = x.Id == current,
        }));
    }

    [HttpDelete("sessions/{id:guid}")]
    public async Task<IActionResult> EndSession(Guid id)
    {
        var s = await Db.UserSessions.FirstOrDefaultAsync(x => x.Id == id && x.UserId == Me);
        if (s is null) return NotFound();
        if (s.RevokedAt is null) { s.RevokedAt = DateTime.UtcNow; s.RevokedReason = "Kullanıcı kapattı"; await Db.SaveChangesAsync(); }
        return NoContent();
    }
}
