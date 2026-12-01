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

// Metin alanı sınırları: çok büyük gövdeyle veritabanını şişirme / servis dışı bırakma denemelerine karşı.
// Tüm istek modellerindeki (record) ortak adlı alanlar tek yerden denetlenir; yeni uçlar da otomatik korunur.
public class InputLimitsFilter : Microsoft.AspNetCore.Mvc.Filters.IActionFilter
{
    public static readonly Dictionary<string, (int Max, string Label)> Limits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Title"] = (200, "Başlık"), ["Name"] = (200, "Ad"), ["FullName"] = (120, "Ad soyad"), ["CompanyName"] = (120, "Şirket adı"),
        ["Email"] = (254, "E-posta"), ["Password"] = (128, "Şifre"), ["CurrentPassword"] = (128, "Şifre"),
        ["Description"] = (20000, "Açıklama"), ["Body"] = (20000, "Metin"), ["Question"] = (2000, "Soru"),
        ["ResolutionNote"] = (5000, "Çözüm notu"), ["Comment"] = (2000, "Yorum"),
    };

    public static string? Check(object? arg)
    {
        if (arg is null || arg is string || arg.GetType().IsPrimitive) return null;
        foreach (var p in arg.GetType().GetProperties())
        {
            if (p.PropertyType != typeof(string) || !Limits.TryGetValue(p.Name, out var lim)) continue;
            if (p.GetValue(arg) is string s && s.Length > lim.Max) return $"{lim.Label} en fazla {lim.Max} karakter olabilir.";
        }
        return null;
    }

    public void OnActionExecuting(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext ctx)
    {
        foreach (var a in ctx.ActionArguments.Values)
            if (Check(a) is string err) { ctx.Result = new Microsoft.AspNetCore.Mvc.BadRequestObjectResult(new { message = err }); return; }
    }

    public void OnActionExecuted(Microsoft.AspNetCore.Mvc.Filters.ActionExecutedContext ctx) { }
}

public static class ErrorHandling
{
    // Beklenmeyen hatada kullanıcıya iç ayrıntı (yığın izi, SQL) gösterilmez; destek için takip numarası verilir, ayrıntı loga yazılır
    public static void UseSafeErrors(this WebApplication app)
    {
        if (app.Environment.IsDevelopment()) return;
        app.UseExceptionHandler(e => e.Run(async ctx =>
        {
            var traceId = System.Diagnostics.Activity.Current?.Id ?? ctx.TraceIdentifier;
            var ex = ctx.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
            ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Hata")
                .LogError(ex, "İşlenmeyen hata {TraceId} {Path}", traceId, ctx.Request.Path);
            ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await ctx.Response.WriteAsJsonAsync(new { message = "Beklenmeyen bir hata oluştu. Sorun sürerse bu numarayı yöneticinize iletin.", traceId });
        }));
    }
}
