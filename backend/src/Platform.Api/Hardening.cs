using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.StaticFiles;

namespace Platform.Api;

// Sunucunun kendi iç servislerine (RAG, Mailpit) giden her isteğe kimlik bilgisini ekler.
// Böylece bu servisler ağdan gelen yabancı istekleri reddedebilir.
public sealed class InternalAuthHandler : DelegatingHandler
{
    private readonly Uri? _rag; private readonly string? _ragKey;
    private readonly Uri? _mail; private readonly string? _mailAuth;

    public InternalAuthHandler(IConfiguration cfg)
    {
        _rag = TryUri(cfg["Rag:Url"]); _ragKey = cfg["Rag:ApiKey"];
        _mail = TryUri(cfg["Mail:Inbound:MailpitUrl"]); _mailAuth = cfg["Mail:Inbound:MailpitAuth"];
    }

    private static Uri? TryUri(string? s) => Uri.TryCreate(s, UriKind.Absolute, out var u) ? u : null;
    private static bool SameOrigin(Uri? a, Uri? b) =>
        a is not null && b is not null && Uri.Compare(a, b, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        if (SameOrigin(req.RequestUri, _rag) && !string.IsNullOrEmpty(_ragKey))
            req.Headers.TryAddWithoutValidation("X-Internal-Key", _ragKey);
        else if (SameOrigin(req.RequestUri, _mail) && !string.IsNullOrEmpty(_mailAuth) && req.Headers.Authorization is null)
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(_mailAuth)));
        return base.SendAsync(req, ct);
    }
}

public static class SecurityRules
{
    public const string DevRagKey = "gelistirme-rag-anahtari-degistirin";
    public const string DevDbPassword = "platform";

    // Canlı ortamda (Production) varsayılan/zayıf gizli bilgilerle açılmayı reddeder. Hata listesi döner.
    public static List<string> ProductionProblems(IConfiguration cfg)
    {
        var p = new List<string>();
        var rag = cfg["Rag:ApiKey"];
        if (string.IsNullOrWhiteSpace(rag) || rag == DevRagKey || rag.Length < 24)
            p.Add("RAG_API_KEY tanımlı değil ya da varsayılan/kısa (en az 24 karakter).");
        var cs = cfg.GetConnectionString("Default") ?? "";
        if (cs.Contains($"Password={DevDbPassword};", StringComparison.OrdinalIgnoreCase) || cs.EndsWith($"Password={DevDbPassword}", StringComparison.OrdinalIgnoreCase))
            p.Add("DB_PASSWORD varsayılan değerde ('platform').");
        return p;
    }

    private static readonly FileExtensionContentTypeProvider Types = new();
    // Tarayıcıda çalışabilecek türler (HTML, SVG, JS) hiçbir zaman kendi türüyle sunulmaz → saklı XSS engellenir
    private static readonly HashSet<string> Dangerous = new(StringComparer.OrdinalIgnoreCase)
    { "text/html", "image/svg+xml", "application/xhtml+xml", "text/javascript", "application/javascript", "text/xml", "application/xml" };

    // Dosya türünü kullanıcının gönderdiği bilgiye değil, uzantıya göre sunucu belirler
    public static string SafeContentType(string fileName)
    {
        if (!Types.TryGetContentType(fileName, out var t)) return "application/octet-stream";
        return Dangerous.Contains(t) ? "application/octet-stream" : t;
    }
}

public static class SecurityHeaders
{
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        if (!ctx.Request.Path.StartsWithSegments("/swagger"))
            h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        if (ctx.Request.IsHttps) h["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        await next();
    });
}
