using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Platform.Api;
using Platform.Domain;
using Xunit;

namespace Platform.UnitTests;

public class SsoTests
{
    [Fact] public void AlanAdlari() => Assert.Equal(new[] { "anka.com", "anka.com.tr" }, SsoService.Domains(" @Anka.com, anka.com.tr ,anka.com, x"));
    [Fact] public void EpostaAlanAdi() { Assert.Equal("anka.com", SsoService.DomainOf("Ayse@ANKA.com")); Assert.Null(SsoService.DomainOf("ayse")); }

    [Fact]
    public void EntraAdresiFirmayaOzelOlmali()
    {
        Assert.Null(SsoService.ValidateAuthority("entra", "https://login.microsoftonline.com/1b2c3d4e-0000-4000-8000-000000000000/v2.0"));
        Assert.NotNull(SsoService.ValidateAuthority("entra", "https://login.microsoftonline.com/common/v2.0"));
        Assert.NotNull(SsoService.ValidateAuthority("entra", "https://login.microsoftonline.com/organizations/v2.0"));
        Assert.NotNull(SsoService.ValidateAuthority("entra", "https://kotu-site.com/abc/v2.0"));
        Assert.NotNull(SsoService.ValidateAuthority("oidc", "http://keycloak.local/realms/esenn"));   // https şart
        Assert.Null(SsoService.ValidateAuthority("oidc", "https://keycloak.anka.com/realms/esenn"));
    }

    [Fact]
    public void GruptanRol()
    {
        var map = new List<GroupRole> { new("g-it", Roles.Agent), new("g-yonetim", Roles.Manager), new("g-yanlis", "Patron") };
        Assert.Equal(Roles.Manager, SsoService.RoleFromGroups(new[] { "g-it", "G-YONETIM" }, map));   // en yetkili kazanır
        Assert.Equal(Roles.Agent, SsoService.RoleFromGroups(new[] { "g-it" }, map));
        Assert.Null(SsoService.RoleFromGroups(new[] { "baska" }, map));                              // eşleşme yoksa dokunulmaz
        Assert.Null(SsoService.RoleFromGroups(new[] { "g-yanlis" }, map));                           // geçersiz rol yok sayılır
    }

    [Fact]
    public void KimlikBilgileri()
    {
        var (sub, email, name, groups) = SsoService.Identity(new[]
        {
            new Claim("oid", "abc-123"), new Claim("preferred_username", "Ayse.Demir@Anka.com"), new Claim("name", "Ayşe Demir"),
            new Claim("groups", "g1"), new Claim("groups", "g2"),
        });
        Assert.Equal("abc-123", sub);
        Assert.Equal("ayse.demir@anka.com", email);
        Assert.Equal("Ayşe Demir", name);
        Assert.Equal(2, groups.Count);
        Assert.Null(SsoService.Identity(new[] { new Claim("preferred_username", "kullanici-adi") }).Email);   // e-posta değilse
    }

    [Fact]
    public void PkceDogru()
    {
        var (v, c) = SsoService.Pkce();
        Assert.Equal(43, v.Length);
        Assert.Equal(SsoService.Base64Url(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(v))), c);
        Assert.DoesNotContain("=", c);
    }

    [Fact]
    public void DurumSifreliVeSureli()
    {
        var svc = new SsoService(new EphemeralDataProtectionProvider(), null!);
        var st = new SsoService.State(Guid.NewGuid(), "n", "v", "c", true, "a@b.com", DateTime.UtcNow.AddMinutes(5));
        var raw = svc.ProtectState(st);
        Assert.DoesNotContain("a@b.com", raw);
        Assert.Equal(st, svc.UnprotectState(raw));
        Assert.Null(svc.UnprotectState(svc.ProtectState(st with { ExpiresAt = DateTime.UtcNow.AddMinutes(-1) })));
        Assert.Null(svc.UnprotectState("bozuk"));
    }

    [Fact]
    public void GizliAnahtarSifreli()
    {
        var svc = new SsoService(new EphemeralDataProtectionProvider(), null!);
        var p = svc.ProtectSecret("cok-gizli");
        Assert.DoesNotContain("cok-gizli", p);
        Assert.Equal("cok-gizli", svc.UnprotectSecret(p));
    }

    [Fact]
    public void YetkilendirmeAdresi()
    {
        var cfg = new Microsoft.IdentityModel.Protocols.OpenIdConnect.OpenIdConnectConfiguration { AuthorizationEndpoint = "https://login.microsoftonline.com/t/oauth2/v2.0/authorize" };
        var url = SsoService.AuthorizeUrl(cfg, new SsoConfig { ClientId = "app-1" }, "https://esenn.anka.com/api/auth/sso/callback", "st", "no", "ch", "ayse@anka.com");
        Assert.StartsWith("https://login.microsoftonline.com/t/oauth2/v2.0/authorize?client_id=app-1&response_type=code", url);
        Assert.Contains("code_challenge_method=S256", url);
        Assert.Contains("domain_hint=anka.com", url);
        Assert.Contains("redirect_uri=https%3A%2F%2Fesenn.anka.com%2Fapi%2Fauth%2Fsso%2Fcallback", url);
    }
}
