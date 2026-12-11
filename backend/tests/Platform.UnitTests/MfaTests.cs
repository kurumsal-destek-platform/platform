using System.Text;
using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class MfaTests
{
    // RFC 6238 ek B test vektörü (SHA1, anahtar "12345678901234567890"), son 6 hane
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");

    [Fact] public void RfcVektoru59() => Assert.Equal("287082", Totp.Code(RfcSecret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(59))));
    [Fact] public void RfcVektoru1111111109() => Assert.Equal("081804", Totp.Code(RfcSecret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(1111111109))));
    [Fact] public void RfcVektoru2000000000() => Assert.Equal("279037", Totp.Code(RfcSecret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(2000000000))));

    [Fact]
    public void Base32GidipGelir()
    {
        var s = Totp.NewSecret();
        Assert.True(s.SequenceEqual(Totp.FromBase32(Totp.Base32(s))));
        Assert.Equal(32, Totp.Base32(s).Length);   // 160 bit → 32 karakter
    }

    [Fact]
    public void SaatFarkiBirAdimTolere()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var prev = Totp.Code(RfcSecret, Totp.StepAt(now) - 1);
        Assert.True(Totp.Verify(RfcSecret, prev, 0, now, out _));
        var old = Totp.Code(RfcSecret, Totp.StepAt(now) - 3);
        Assert.False(Totp.Verify(RfcSecret, old, 0, now, out _));
    }

    [Fact]
    public void AyniKodIkiKezKullanilamaz()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var code = Totp.Code(RfcSecret, Totp.StepAt(now));
        Assert.True(Totp.Verify(RfcSecret, code, 0, now, out var step));
        Assert.False(Totp.Verify(RfcSecret, code, step, now, out _));
    }

    [Fact] public void BosVeHatalıKod() { Assert.False(Totp.Verify(RfcSecret, null, 0, DateTimeOffset.UtcNow, out _)); Assert.False(Totp.Verify(RfcSecret, "12a45", 0, DateTimeOffset.UtcNow, out _)); }

    [Fact]
    public void BoslukluKodKabul()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        var c = Totp.Code(RfcSecret, Totp.StepAt(now));
        Assert.True(Totp.Verify(RfcSecret, c[..3] + " " + c[3..], 0, now, out _));
    }

    [Fact]
    public void KurtarmaKoduTekKullanimlik()
    {
        var codes = RecoveryCodes.Generate();
        Assert.Equal(10, codes.Distinct().Count());
        var hashes = codes.Select(RecoveryCodes.Hash).ToArray();
        Assert.True(RecoveryCodes.TryUse(ref hashes, codes[3].ToUpperInvariant()));   // büyük harf, tire önemsiz
        Assert.Equal(9, hashes.Length);
        Assert.False(RecoveryCodes.TryUse(ref hashes, codes[3]));
        Assert.False(RecoveryCodes.TryUse(ref hashes, "yanlis-kod1"));
    }

    [Fact]
    public void OtpauthAdresi()
    {
        var u = Totp.OtpAuthUri("JBSWY3DPEHPK3PXP", "ayse@anka.com", "ESENN");
        Assert.StartsWith("otpauth://totp/ESENN:ayse%40anka.com?secret=JBSWY3DPEHPK3PXP&issuer=ESENN", u);
    }
}

public class MfaProtectorTests
{
    [Fact]
    public void SifreliSaklanirVeGeriCozulur()
    {
        var p = new MfaSecretProtector(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        var s = Totp.NewSecret();
        var stored = p.Protect(s);
        Assert.DoesNotContain(Totp.Base32(s), stored);
        Assert.True(s.SequenceEqual(p.Unprotect(stored)!));
        Assert.Null(p.Unprotect("bozuk-veri"));
    }
}
