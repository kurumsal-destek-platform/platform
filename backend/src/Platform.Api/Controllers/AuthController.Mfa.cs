using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;

namespace Platform.Api.Controllers;

public record MfaLoginRequest(string MfaToken, string? Code, string? RecoveryCode, bool RememberMe = false);
public record MfaCodeRequest(string Code);
public record MfaDisableRequest(string Password, string Code);
public record MfaPolicyRequest(bool Require);

// İki adımlı doğrulama (MFA): kurulum, giriş ikinci adımı, kurtarma kodları, firma politikası
public partial class AuthController
{
    private static readonly TimeSpan MfaChallengeLife = TimeSpan.FromMinutes(5);
    private const string Issuer = "ESENN";

    // Şifre (ya da e-posta bağlantısı) doğrulandıktan sonra çağrılır: MFA açıksa oturum yerine kısa ömürlü
    // bir "kod bekleniyor" bileti döner; açık değilse oturum açılır.
    private async Task<object> CompleteLoginAsync(User user, bool remember)
    {
        if (!user.MfaEnabled) return await SessionAsync(user, remember);
        var ticket = await AuthTokens.IssueAsync(Db, user.Id, TokenPurposes.MfaChallenge, MfaChallengeLife);
        await Db.SaveChangesAsync();
        return new { mfaRequired = true, mfaToken = ticket, message = "Doğrulama uygulamanızdaki 6 haneli kodu girin." };
    }

    // ---- Giriş: ikinci adım ----
    [AllowAnonymous, EnableRateLimiting("auth")]
    [HttpPost("login/mfa")]
    public async Task<IActionResult> LoginMfa(MfaLoginRequest req)
    {
        const string expired = "Doğrulama süresi doldu. Lütfen yeniden giriş yapın.";
        var t = await AuthTokens.FindValidAsync(Db, req.MfaToken ?? "", TokenPurposes.MfaChallenge);
        if (t is null) return Unauthorized(new { message = expired, code = "mfa_expired" });
        var user = await Db.Users.IgnoreQueryFilters().FirstAsync(u => u.Id == t.UserId);
        if (!user.IsActive || !user.MfaEnabled) return Unauthorized(new { message = expired, code = "mfa_expired" });
        if (user.LockoutEnd > DateTime.UtcNow)
            return Unauthorized(new { message = "Çok fazla hatalı deneme. Hesabınız geçici olarak kilitlendi.", code = "locked" });

        var ok = false;
        if (!string.IsNullOrWhiteSpace(req.RecoveryCode))
        {
            var codes = user.MfaRecoveryCodes;
            ok = RecoveryCodes.TryUse(ref codes, req.RecoveryCode);
            if (ok) user.MfaRecoveryCodes = codes;
        }
        else if (_mfa.Unprotect(user.MfaSecret) is byte[] secret &&
                 Totp.Verify(secret, req.Code, user.MfaLastStep, DateTimeOffset.UtcNow, out var step))
        {
            ok = true;
            user.MfaLastStep = step;
        }

        if (!ok)
        {
            // Yanlış kodlar da şifre gibi sayılır: 5 hatada 15 dk kilit (kod tahminine karşı)
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedAttempts)
            {
                user.LockoutEnd = DateTime.UtcNow.Add(LockoutTime);
                user.FailedLoginCount = 0;
                t.UsedAt = DateTime.UtcNow;   // bilet de yanar: yeniden şifreyle başlanır
            }
            await Db.SaveChangesAsync();
            return Unauthorized(new { message = "Kod hatalı ya da süresi geçmiş.", code = "mfa_invalid" });
        }

        t.UsedAt = DateTime.UtcNow;
        user.FailedLoginCount = 0;
        user.LockoutEnd = null;
        user.LastLoginAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        var usedRecovery = !string.IsNullOrWhiteSpace(req.RecoveryCode);
        return Ok(await SessionAsync(user, req.RememberMe, usedRecovery ? user.MfaRecoveryCodes.Length : null));
    }

    // ---- Kurulum ----
    // 1) Yeni gizli anahtar üretilir (henüz açılmaz), QR için otpauth adresi döner
    [HttpPost("mfa/setup")]
    public async Task<IActionResult> MfaSetup()
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == Me);
        if (user is null) return Unauthorized();
        if (user.MfaEnabled) return Conflict(new { message = "İki adımlı doğrulama zaten açık." });
        var secret = Totp.NewSecret();
        user.MfaSecret = _mfa.Protect(secret);
        user.MfaLastStep = 0;
        await Db.SaveChangesAsync();
        var b32 = Totp.Base32(secret);
        return Ok(new { secret = b32, otpauthUri = Totp.OtpAuthUri(b32, user.Email, Issuer) });
    }

    // 2) Uygulamadaki ilk kod doğrulanınca açılır; 10 kurtarma kodu SADECE BU CEVAPTA görünür
    [HttpPost("mfa/enable")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> MfaEnable(MfaCodeRequest req)
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == Me);
        if (user is null) return Unauthorized();
        if (user.MfaEnabled) return Conflict(new { message = "İki adımlı doğrulama zaten açık." });
        var secret = _mfa.Unprotect(user.MfaSecret);
        if (secret is null) return BadRequest(new { message = "Önce kurulumu başlatın." });
        if (!Totp.Verify(secret, req.Code, user.MfaLastStep, DateTimeOffset.UtcNow, out var step))
            return BadRequest(new { message = "Kod hatalı. Telefonunuzun saatinin doğru olduğundan emin olun." });

        var codes = RecoveryCodes.Generate();
        user.MfaEnabled = true;
        user.MfaEnabledAt = DateTime.UtcNow;
        user.MfaLastStep = step;
        user.MfaRecoveryCodes = codes.Select(RecoveryCodes.Hash).ToArray();
        await Db.SaveChangesAsync();
        return Ok(new { recoveryCodes = codes });
    }

    // Kapatma: şifre + güncel kod ister (açık bırakılmış bir oturumdan kapatılamasın). Firma zorunlu tuttuysa kapatılamaz.
    [HttpPost("mfa/disable")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> MfaDisable(MfaDisableRequest req)
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == Me);
        if (user is null) return Unauthorized();
        if (!user.MfaEnabled) return BadRequest(new { message = "İki adımlı doğrulama zaten kapalı." });
        if (await Db.TenantSettings.AnyAsync(x => x.RequireMfa))
            return Forbidden("Şirketiniz iki adımlı doğrulamayı zorunlu tutuyor; kapatılamaz.");
        if (_hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password ?? "") == PasswordVerificationResult.Failed)
            return BadRequest(new { message = "Şifre hatalı." });
        var secret = _mfa.Unprotect(user.MfaSecret);
        if (secret is null || !Totp.Verify(secret, req.Code, user.MfaLastStep, DateTimeOffset.UtcNow, out _))
            return BadRequest(new { message = "Kod hatalı." });

        ClearMfa(user);
        await Db.SaveChangesAsync();
        return NoContent();
    }

    // Yeni kurtarma kodları (eskiler geçersiz olur); güncel kod ister
    [HttpPost("mfa/recovery-codes")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> MfaNewRecoveryCodes(MfaCodeRequest req)
    {
        var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == Me);
        if (user is null) return Unauthorized();
        var secret = _mfa.Unprotect(user.MfaSecret);
        if (!user.MfaEnabled || secret is null || !Totp.Verify(secret, req.Code, user.MfaLastStep, DateTimeOffset.UtcNow, out var step))
            return BadRequest(new { message = "Kod hatalı." });
        var codes = RecoveryCodes.Generate();
        user.MfaRecoveryCodes = codes.Select(RecoveryCodes.Hash).ToArray();
        user.MfaLastStep = step;
        await Db.SaveChangesAsync();
        return Ok(new { recoveryCodes = codes });
    }

    // Firma politikası (sadece Admin): açılınca MFA kurmamış herkes girişten sonra kurulum ekranına yönlenir,
    // kurana kadar başka hiçbir işlem yapamaz (Program.cs: MfaSetupGate)
    [HttpPut("mfa/policy")]
    public async Task<IActionResult> MfaPolicy(MfaPolicyRequest req)
    {
        if (MyRole != Roles.Admin) return Forbidden("Bu ayarı sadece Admin değiştirebilir.");
        var me = await Db.Users.FirstAsync(u => u.Id == Me);
        if (req.Require && !me.MfaEnabled)
            return BadRequest(new { message = "Zorunlu tutmadan önce kendi hesabınızda iki adımlı doğrulamayı açın." });
        var s = await Db.TenantSettings.FirstOrDefaultAsync();
        if (s is null) { s = new TenantSettings { TenantId = me.TenantId }; Db.TenantSettings.Add(s); }
        s.RequireMfa = req.Require;
        await Db.SaveChangesAsync();
        var without = await Db.Users.CountAsync(u => u.IsActive && u.PasswordHash != "" && !u.MfaEnabled);
        return Ok(new { requireMfa = s.RequireMfa, usersWithoutMfa = without });
    }

    internal static void ClearMfa(User user)
    {
        user.MfaEnabled = false;
        user.MfaSecret = null;
        user.MfaRecoveryCodes = Array.Empty<string>();
        user.MfaEnabledAt = null;
        user.MfaLastStep = 0;
    }
}
