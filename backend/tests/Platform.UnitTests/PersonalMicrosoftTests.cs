using System.Security.Claims;
using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class PersonalMicrosoftTests
{
    private const string Template = "https://login.microsoftonline.com/{tenantid}/v2.0";
    private const string School = "3f1a2b4c-5d6e-4f70-8192-a3b4c5d6e7f8";

    private static Claim[] Claims(string tid, string? email = "ogrenci@uni.edu.tr", string? edov = null) =>
        new[] { new Claim("tid", tid), new Claim("oid", "11111111-2222-3333-4444-555555555555"), new Claim("name", "Ayşe Öğrenci") }
            .Concat(email is null ? Array.Empty<Claim>() : new[] { new Claim("preferred_username", email) })
            .Concat(edov is null ? Array.Empty<Claim>() : new[] { new Claim("xms_edov", edov) }).ToArray();

    [Fact]
    public void Issuer_must_be_the_template_filled_with_the_tokens_own_tenant()
    {
        Assert.True(PersonalMicrosoft.IssuerMatches(Template, $"https://login.microsoftonline.com/{School}/v2.0", School));
        // Başka bir kiracının yayıncısıyla gelen jeton (tid ile yayıncı uyuşmuyor) reddedilir
        Assert.False(PersonalMicrosoft.IssuerMatches(Template, $"https://login.microsoftonline.com/{School}/v2.0", PersonalMicrosoft.ConsumersTenant));
        Assert.False(PersonalMicrosoft.IssuerMatches(Template, $"https://evil.example.com/{School}/v2.0", School));
        Assert.False(PersonalMicrosoft.IssuerMatches(Template, "https://login.microsoftonline.com/{tenantid}/v2.0", "{tenantid}"));
        Assert.False(PersonalMicrosoft.IssuerMatches(Template, null, School));
        Assert.False(PersonalMicrosoft.IssuerMatches(Template, $"https://login.microsoftonline.com/{School}/v2.0", null));
    }

    [Fact]
    public void Identity_key_is_tenant_and_object_id_not_email()
    {
        var id = PersonalMicrosoft.IdentityOf(Claims(School))!;
        Assert.Equal($"ms:{School}:11111111-2222-3333-4444-555555555555", id.Subject);
        Assert.Equal("ogrenci@uni.edu.tr", id.Email);
        Assert.Equal("Ayşe Öğrenci", id.Name);
        Assert.False(id.IsPersonalAccount);
    }

    [Fact]
    public void School_email_is_unverified_unless_microsoft_marks_domain_owner_verified()
    {
        Assert.False(PersonalMicrosoft.IdentityOf(Claims(School))!.EmailVerified);
        Assert.False(PersonalMicrosoft.IdentityOf(Claims(School, edov: "false"))!.EmailVerified);
        Assert.True(PersonalMicrosoft.IdentityOf(Claims(School, edov: "true"))!.EmailVerified);
        Assert.True(PersonalMicrosoft.IdentityOf(Claims(School, edov: "1"))!.EmailVerified);
    }

    [Fact]
    public void Personal_microsoft_account_email_is_verified()
    {
        var id = PersonalMicrosoft.IdentityOf(Claims(PersonalMicrosoft.ConsumersTenant, "Ayse@Outlook.com"))!;
        Assert.True(id.IsPersonalAccount);
        Assert.True(id.EmailVerified);
        Assert.Equal("ayse@outlook.com", id.Email);
    }

    [Fact]
    public void Missing_tenant_or_object_id_gives_no_identity()
    {
        Assert.Null(PersonalMicrosoft.IdentityOf(new[] { new Claim("oid", "x") }));
        Assert.Null(PersonalMicrosoft.IdentityOf(new[] { new Claim("tid", "kiracı-değil"), new Claim("oid", "x") }));
        Assert.Null(PersonalMicrosoft.IdentityOf(Claims(School, email: "e-posta-değil"))!.Email);
    }

    [Fact]
    public void Join_codes_are_readable_random_and_stored_as_hash()
    {
        var a = PersonalMicrosoft.NewJoinCode();
        var b = PersonalMicrosoft.NewJoinCode();
        Assert.Matches("^ESN-[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$", a);
        Assert.NotEqual(a, b);
        var n = PersonalMicrosoft.NormalizeJoinCode(a)!;
        Assert.Equal(8, n.Length);
        Assert.Equal(64, PersonalMicrosoft.HashJoinCode(n).Length);
        Assert.NotEqual(PersonalMicrosoft.HashJoinCode(n), PersonalMicrosoft.HashJoinCode(PersonalMicrosoft.NormalizeJoinCode(b)!));
    }

    [Theory]
    [InlineData("ESN-7K2Q-9MXD", "7K2Q9MXD")]
    [InlineData("esn 7k2q 9mxd", "7K2Q9MXD")]
    [InlineData("7K2Q9MXD", "7K2Q9MXD")]
    [InlineData("ESN-7K2Q-9MXO", "7K2Q9MX0")]   // O → 0
    [InlineData("ESN-7K2I-9MXD", "7K219MXD")]   // I → 1
    public void Join_code_input_is_forgiving(string input, string normalized) =>
        Assert.Equal(normalized, PersonalMicrosoft.NormalizeJoinCode(input));

    [Theory]
    [InlineData("")] [InlineData("   ")] [InlineData("ESN-12")] [InlineData("ESN-7K2Q-9MXD-EXTRA")] [InlineData("ESN-7K2Q-9MXU")]
    public void Malformed_join_codes_are_rejected(string input) => Assert.Null(PersonalMicrosoft.NormalizeJoinCode(input));

    [Fact]
    public void Missing_join_code_is_rejected() => Assert.Null(PersonalMicrosoft.NormalizeJoinCode(null));

    // ---- Deneme modu kimliği (Entra kaydı olmadan yerel deneme)
    [Fact]
    public void Deneme_kimligi_ayni_epostaya_hep_ayni_kimligi_verir()
    {
        var a = PersonalMicrosoft.DemoIdentity("Ayse@Okul.edu.tr ", "Ayşe", "school")!;
        var b = PersonalMicrosoft.DemoIdentity("ayse@okul.edu.tr", null, "school")!;
        Assert.Equal(a.Subject, b.Subject);
        Assert.Equal("ayse@okul.edu.tr", a.Email);
        Assert.Equal(PersonalMicrosoft.DemoSchoolTenant, a.Tid);
        Assert.True(a.EmailVerified);
        Assert.False(a.IsPersonalAccount);
    }

    [Fact]
    public void Deneme_kisisel_hesap_kisisel_kiracidan_gelir()
    {
        var p = PersonalMicrosoft.DemoIdentity("mehmet@outlook.com", "Mehmet", "personal")!;
        Assert.True(p.IsPersonalAccount);
        Assert.Equal(PersonalMicrosoft.ConsumersTenant, p.Tid);
        Assert.StartsWith("ms:" + PersonalMicrosoft.ConsumersTenant + ":", p.Subject);
    }

    [Fact]
    public void Deneme_dogrulanmamis_okul_epostasi_ve_bozuk_eposta()
    {
        Assert.False(PersonalMicrosoft.DemoIdentity("x@okul.edu.tr", null, "school_unverified")!.EmailVerified);
        Assert.Null(PersonalMicrosoft.DemoIdentity("eposta-degil", null, "school"));
        Assert.Null(PersonalMicrosoft.DemoIdentity("", null, "school"));
    }
}
