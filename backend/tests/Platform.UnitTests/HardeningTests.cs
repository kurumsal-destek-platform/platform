using System.Net;
using Microsoft.Extensions.Configuration;
using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class HardeningTests
{
    private static IConfiguration Cfg(params (string k, string v)[] kv) =>
        new ConfigurationBuilder().AddInMemoryCollection(kv.Select(x => new KeyValuePair<string, string?>(x.k, x.v))).Build();

    // Ek dosyaların türü uzantıdan belirlenir; tarayıcıda kod çalıştırabilecek türler indirme olarak sunulur
    [Fact] public void PdfTuruKorunur() => Assert.Equal("application/pdf", SecurityRules.SafeContentType("fatura.pdf"));
    [Fact] public void PngTuruKorunur() => Assert.Equal("image/png", SecurityRules.SafeContentType("ekran.PNG"));
    [Fact] public void HtmlIndirilir() => Assert.Equal("application/octet-stream", SecurityRules.SafeContentType("x.html"));
    [Fact] public void SvgIndirilir() => Assert.Equal("application/octet-stream", SecurityRules.SafeContentType("logo.svg"));
    [Fact] public void BilinmeyenIndirilir() => Assert.Equal("application/octet-stream", SecurityRules.SafeContentType("dosya.xyz123"));

    [Fact]
    public void CanliOrtamVarsayilanSifreleriReddeder()
    {
        var p = SecurityRules.ProductionProblems(Cfg(
            ("Rag:ApiKey", SecurityRules.DevRagKey),
            ("ConnectionStrings:Default", "Host=db;Database=platform;Username=platform;Password=platform")));
        Assert.Equal(2, p.Count);
    }

    [Fact]
    public void CanliOrtamGucluAyarlaAcilir()
    {
        var p = SecurityRules.ProductionProblems(Cfg(
            ("Rag:ApiKey", "k3J9xQ2mV8pL4tR7wZ1yB6nD"),
            ("ConnectionStrings:Default", "Host=db;Password=Uz0nVeR4stgele;Database=platform")));
        Assert.Equal(0, p.Count);
    }

    [Fact]
    public async Task RagIstegineAnahtarEklenir()
    {
        var seen = new Capture();
        var h = new InternalAuthHandler(Cfg(("Rag:Url", "http://rag:8000"), ("Rag:ApiKey", "gizli"),
            ("Mail:Inbound:MailpitUrl", "http://mailpit:8025/mail"), ("Mail:Inbound:MailpitAuth", "u:p"))) { InnerHandler = seen };
        var c = new HttpClient(h);
        await c.GetAsync("http://rag:8000/search");
        Assert.True(seen.Last!.Headers.TryGetValues("X-Internal-Key", out var v) && v.Single() == "gizli");
        await c.GetAsync("http://mailpit:8025/mail/api/v1/messages");
        Assert.Equal("Basic", seen.Last!.Headers.Authorization?.Scheme);
        // Başka bir adrese anahtar sızmaz
        await c.GetAsync("http://example.com/");
        Assert.False(seen.Last!.Headers.Contains("X-Internal-Key"));
        Assert.Null(seen.Last!.Headers.Authorization);
    }

    private sealed class Capture : HttpMessageHandler
    {
        public HttpRequestMessage? Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        { Last = r; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)); }
    }
}
