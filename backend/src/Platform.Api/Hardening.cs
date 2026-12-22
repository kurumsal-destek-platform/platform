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
        h["Cross-Origin-Resource-Policy"] = "same-origin";
        h["Cross-Origin-Opener-Policy"] = "same-origin";
        // Adres ya da sorguda NUL karakteri: PostgreSQL metinde kabul etmez (500 yerine anlaşılır 400)
        if (ctx.Request.QueryString.Value?.Contains("%00", StringComparison.Ordinal) == true || (ctx.Request.Path.Value?.Contains('\0') ?? false))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            await ctx.Response.WriteAsJsonAsync(new { message = "İstekte geçersiz karakter var." });
            return;
        }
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

    public const string BadChar = "Metinde geçersiz karakter (NUL) var.";

    // PostgreSQL metin alanlarında NUL (\0) karakterini reddeder; yakalanmazsa 500 olur
    private static bool HasNul(string? s) => s is not null && s.Contains('\0');

    public static string? Check(object? arg) => Check(arg, 0);

    // İç içe nesneler de denetlenir (ör. içe aktarmada Sections[].Body); derinlik sınırlı
    private static string? Check(object? arg, int depth)
    {
        if (arg is null || depth > 3) return null;
        var type = arg.GetType();
        if (type.IsPrimitive || type.IsEnum || arg is decimal or DateTime or DateTimeOffset or Guid or TimeSpan) return null;
        if (arg is string str) return HasNul(str) ? BadChar : null;
        if (type.Namespace?.StartsWith("Platform.", StringComparison.Ordinal) != true) return null;   // sadece kendi istek modellerimiz
        foreach (var p in type.GetProperties())
        {
            if (p.GetIndexParameters().Length > 0) continue;
            if (p.PropertyType == typeof(string))
            {
                var s = p.GetValue(arg) as string;
                if (HasNul(s)) return BadChar;
                // Uzunluk sınırı üst düzey alanlara uygulanır (iç içe içe aktarma bölümleri uzun olabilir); NUL her yerde reddedilir
                if (depth == 0 && Limits.TryGetValue(p.Name, out var lim) && s is not null && s.Length > lim.Max) return $"{lim.Label} en fazla {lim.Max} karakter olabilir.";
            }
            else if (typeof(IDictionary<string, string?>).IsAssignableFrom(p.PropertyType))
            {
                if (p.GetValue(arg) is IDictionary<string, string?> d && d.Any(kv => HasNul(kv.Key) || HasNul(kv.Value))) return BadChar;
            }
            else if (typeof(IEnumerable<string>).IsAssignableFrom(p.PropertyType))
            {
                if (p.GetValue(arg) is IEnumerable<string> list && list.Any(HasNul)) return BadChar;
            }
            else if (p.PropertyType.IsArray && p.PropertyType.GetElementType() is { IsClass: true } el && el.Namespace?.StartsWith("Platform.", StringComparison.Ordinal) == true)
            {
                if (p.GetValue(arg) is Array arr)
                    foreach (var item in arr) if (Check(item, depth + 1) is string e) return e;
            }
            else if (p.PropertyType.IsClass && p.PropertyType.Namespace?.StartsWith("Platform.", StringComparison.Ordinal) == true)
            {
                if (Check(p.GetValue(arg), depth + 1) is string e) return e;
            }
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
