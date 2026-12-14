using Microsoft.AspNetCore.Http;
using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class SessionTests
{
    private static HttpRequest Req(string method, string path, Action<DefaultHttpContext>? setup = null)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Method = method;
        ctx.Request.Path = path;
        setup?.Invoke(ctx);
        return ctx.Request;
    }

    private static void Cookies(DefaultHttpContext c, string cookie) => c.Request.Headers.Cookie = cookie;

    [Fact] public void OkumaIstegiDenetlenmez() => Assert.False(CsrfProtection.Required(Req("GET", "/api/tickets", c => Cookies(c, "esenn_at=x"))));
    [Fact] public void CerezsizIstekDenetlenmez() => Assert.False(CsrfProtection.Required(Req("POST", "/api/tickets")));
    [Fact] public void BaslikliIstekDenetlenmez() => Assert.False(CsrfProtection.Required(Req("POST", "/api/tickets", c => { Cookies(c, "esenn_at=x"); c.Request.Headers.Authorization = "Bearer y"; })));
    [Fact] public void GirisAcik() => Assert.False(CsrfProtection.Required(Req("POST", "/api/auth/login", c => Cookies(c, "esenn_at=x"))));
    [Fact] public void CerezliDegisiklikDenetlenir() => Assert.True(CsrfProtection.Required(Req("POST", "/api/tickets", c => Cookies(c, "esenn_at=x"))));
    [Fact] public void YenilemeDenetlenir() => Assert.True(CsrfProtection.Required(Req("POST", "/api/auth/refresh", c => Cookies(c, "esenn_rt=x"))));

    [Fact]
    public void EslesenBaslikGecer()
    {
        Assert.True(CsrfProtection.Valid(Req("POST", "/api/tickets", c => { Cookies(c, "esenn_csrf=abc123"); c.Request.Headers["X-CSRF-Token"] = "abc123"; })));
        Assert.False(CsrfProtection.Valid(Req("POST", "/api/tickets", c => { Cookies(c, "esenn_csrf=abc123"); c.Request.Headers["X-CSRF-Token"] = "baska"; })));
        Assert.False(CsrfProtection.Valid(Req("POST", "/api/tickets", c => Cookies(c, "esenn_csrf=abc123"))));
    }

    [Fact] public void CihazAdi() => Assert.Equal("Edge · Windows", SessionCookies.Device("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36 Edg/131.0"));
    [Fact] public void CihazAdiIphone() => Assert.Equal("Safari · iPhone", SessionCookies.Device("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Version/18.0 Mobile/15E148 Safari/604.1"));
    [Fact] public void AnahtarlarFarkliVeOzetSabit() { var a = SessionCookies.NewSecret(); Assert.NotEqual(a, SessionCookies.NewSecret()); Assert.Equal(SessionCookies.Hash(a), SessionCookies.Hash(a)); }
}
