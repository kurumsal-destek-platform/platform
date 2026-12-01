using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class PiiShieldTests
{
    private static string M(string s) => PiiShield.Mask(s).Text;
    private static string[] Types(string s) => PiiShield.Scan(s).Select(f => f.Type).ToArray();

    [Fact] public void GecerliTcYakalanir() => Assert.Equal("TC: •••••••••46", M("TC: 10000000146"));
    [Fact] public void RastgeleOnBirHaneYakalanmaz() => Assert.Equal(0, PiiShield.Scan("Sipariş no 12345678901").Count);
    [Fact] public void KartNumarasiMaskelenir() => Assert.Equal("kartım •••• •••• •••• 1111 çekmedi", M("kartım 4111 1111 1111 1111 çekmedi"));
    [Fact] public void LuhnGecmeyenKartYakalanmaz() => Assert.Equal(0, PiiShield.Scan("fatura 4111 1111 1111 1112").Count);
    [Fact] public void TekrarliRakamKartSayilmaz() => Assert.Equal(0, PiiShield.Scan("0000 0000 0000 0000").Count);
    [Fact] public void IbanMaskelenir() => Assert.Equal("IBAN: TR•• •••• •••• •••• •••• 1326 numaralı", M("IBAN: TR33 0006 1005 1978 6457 8413 26 numaralı"));
    [Fact] public void BosluksuzIban() => Assert.Equal(PiiShield.Iban, Types("TR330006100519786457841326").Single());
    [Fact] public void YanlisIbanYakalanmaz() => Assert.Equal(0, PiiShield.Scan("TR330006100519786457841327").Count);
    [Fact] public void SifreIkiNoktaIle() => Assert.Equal("şifre: [gizlendi] ama giremiyorum", M("şifre: Yaz2024! ama giremiyorum"));
    [Fact] public void SifremBosluklaRakamliysa() => Assert.Equal("şifrem [gizlendi] çalışmıyor", M("şifrem Ankara06 çalışmıyor"));
    [Fact] public void SifremiUnuttumDokunulmaz() => Assert.Equal("Şifremi unuttum, şifre sıfırlama gelmedi", M("Şifremi unuttum, şifre sıfırlama gelmedi"));
    [Fact] public void SifremCalismiyorDokunulmaz() => Assert.Equal(0, PiiShield.Scan("şifrem çalışmıyor").Count);
    [Fact] public void PasswordIngilizce() => Assert.Equal("password=[gizlendi]", M("password=Hunter22"));

    [Fact]
    public void TelefonSadeceUyarilir()
    {
        var (text, f) = PiiShield.Mask("Beni 0532 123 45 67 numarasından arayın");
        Assert.Equal("Beni 0532 123 45 67 numarasından arayın", text);
        Assert.Single(f);
        Assert.False(f[0].Masked);
    }

    [Fact]
    public void BirdenFazlaTurSayilir()
    {
        var s = new PiiShield.Session();
        s.Clean("TC 10000000146, kart 4111111111111111, şifre: abc123");
        Assert.Equal(3, s.Total);
        Assert.Equal(1, s.Counts[PiiShield.Card]);
    }

    [Fact] public void NullGuvenli() => Assert.Equal("", M(null!));
}
