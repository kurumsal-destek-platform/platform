using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Platform.Api;

// İki adımlı doğrulama (TOTP, RFC 6238): Google Authenticator / Microsoft Authenticator gibi uygulamalarla çalışır.
// Telefon 30 saniyede bir 6 haneli kod üretir; sunucu aynı gizli anahtarla aynı kodu hesaplayıp karşılaştırır.
public static class Totp
{
    public const int Digits = 6, StepSeconds = 30;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(20);   // 160 bit (RFC 4226 önerisi)

    public static string Base32(byte[] data)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = (buffer << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    public static byte[] FromBase32(string s)
    {
        s = s.Trim().TrimEnd('=').Replace(" ", "").ToUpperInvariant();
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in s)
        {
            var v = Alphabet.IndexOf(c);
            if (v < 0) throw new FormatException("Geçersiz anahtar");
            buffer = (buffer << 5) | v; bits += 5;
            if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; }
        }
        return bytes.ToArray();
    }

    public static long StepAt(DateTimeOffset t) => t.ToUnixTimeSeconds() / StepSeconds;

    public static string Code(byte[] secret, long step)
    {
        var counter = BitConverter.GetBytes(step);
        if (BitConverter.IsLittleEndian) Array.Reverse(counter);
        var hash = HMACSHA1.HashData(secret, counter);
        var offset = hash[^1] & 0x0f;
        var bin = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (bin % 1_000_000).ToString("D6");
    }

    // Saat farkına karşı bir önceki ve bir sonraki 30 sn de kabul edilir. Aynı kod iki kez kullanılamaz:
    // kabul edilen adım lastStep'ten büyük olmalı (kodu omuz üstünden gören biri tekrar giremez).
    public static bool Verify(byte[] secret, string? code, long lastStep, DateTimeOffset now, out long matchedStep)
    {
        matchedStep = 0;
        code = new string((code ?? "").Where(char.IsAsciiDigit).ToArray());
        if (code.Length != Digits) return false;
        var current = StepAt(now);
        for (var s = current - 1; s <= current + 1; s++)
        {
            if (s <= lastStep) continue;
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(secret, s)), Encoding.ASCII.GetBytes(code)))
            {
                matchedStep = s;
                return true;
            }
        }
        return false;
    }

    // Uygulamanın QR koddan okuduğu adres
    public static string OtpAuthUri(string base32Secret, string account, string issuer) =>
        $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}" +
        $"?secret={base32Secret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits={Digits}&period={StepSeconds}";
}

// Telefon kaybolursa: tek kullanımlık 10 kurtarma kodu. Veritabanında sadece özetleri durur.
public static class RecoveryCodes
{
    private const string Chars = "abcdefghjkmnpqrstuvwxyz23456789";   // karışan karakterler yok (0/o, 1/l/i)

    public static List<string> Generate(int count = 10) =>
        Enumerable.Range(0, count).Select(_ =>
        {
            var c = RandomNumberGenerator.GetString(Chars, 10);
            return $"{c[..5]}-{c[5..]}";
        }).ToList();

    public static string Normalize(string code) => new string(code.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Normalize(code))));

    // Eşleşirse kodu listeden düşürür (tek kullanımlık) ve true döner
    public static bool TryUse(ref string[] hashes, string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || Normalize(code).Length != 10) return false;
        var h = Hash(code);
        var hit = hashes.FirstOrDefault(x => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(x), Encoding.ASCII.GetBytes(h)));
        if (hit is null) return false;
        hashes = hashes.Where(x => x != hit).ToArray();
        return true;
    }
}

// MFA gizli anahtarı veritabanında şifreli durur (ASP.NET Data Protection). Veritabanı yedeği çalınsa da
// anahtar okunamaz; şifre çözme anahtarları API konteynerinin "keys" biriminde (docker-compose) saklanır.
public sealed class MfaSecretProtector
{
    private readonly IDataProtector _p;
    public MfaSecretProtector(IDataProtectionProvider provider) => _p = provider.CreateProtector("ESENN.Mfa.Secret.v1");
    public string Protect(byte[] secret) => _p.Protect(Convert.ToBase64String(secret));
    public byte[]? Unprotect(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return null;
        try { return Convert.FromBase64String(_p.Unprotect(stored)); }
        catch (CryptographicException) { return null; }   // anahtarlar kaybolduysa: Admin MFA'yı sıfırlar
    }
}

// Firma "MFA zorunlu" dediyse, kurmamış kullanıcı kurulumu bitirene kadar sadece şu uçları kullanabilir.
// Kontrol JWT doğrulanırken yapılır (Program.cs → OnTokenValidated); politika açıldığı an tüm oturumlarda geçerlidir.
public static class MfaSetupGate
{
    public const string Key = "mfa_setup_required";
    private static readonly string[] Allowed =
        { "/api/auth/me", "/api/auth/mfa/setup", "/api/auth/mfa/enable", "/api/auth/logout-all", "/api/auth/me/appearance", "/api/notifications" };

    public static IApplicationBuilder UseMfaSetupGate(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var path = ctx.Request.Path.Value ?? "";
        if (ctx.Items.ContainsKey(Key) && path.StartsWith("/api/") && !Allowed.Any(a => path.Equals(a, StringComparison.OrdinalIgnoreCase)))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsJsonAsync(new
            {
                message = "Şirketiniz iki adımlı doğrulamayı zorunlu tutuyor. Devam etmek için Profil > Güvenlik'ten kurun.",
                code = "mfa_setup_required",
            });
            return;
        }
        await next();
    });
}
