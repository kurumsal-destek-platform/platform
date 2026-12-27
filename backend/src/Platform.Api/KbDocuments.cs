using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Platform.Domain;

namespace Platform.Api;

// Bilgi bankasına belge yükleme kuralları (saf fonksiyonlar, birim testi var) ve belgeyi bölümlere ayıran servis çağrısı
public static class DocumentRules
{
    public const long MaxBytes = 20 * 1024 * 1024;
    public static readonly string[] Extensions = { ".pdf", ".docx", ".txt", ".md", ".markdown", ".html", ".htm" };

    public record Section(string Title, string Body, string? Path, int? Page);
    public record Change(List<(Article Old, Section New)> Updated, List<Article> Unchanged, List<Section> Added, List<Article> Removed);

    public static string? Validate(string? fileName, long size)
    {
        if (size <= 0) return "Dosya boş.";
        if (size > MaxBytes) return "Dosya en fazla 20 MB olabilir.";
        return Extensions.Contains(Path.GetExtension(fileName ?? "").ToLowerInvariant()) ? null : "PDF, Word (.docx), TXT, Markdown veya HTML yükleyin.";
    }

    // Yol ve denetim karakteri içermeyen, makul uzunlukta ad
    public static string SafeName(string? fileName)
    {
        var name = new string((fileName ?? "").Split('/', '\\').Last().Where(c => !char.IsControl(c)).ToArray()).Trim();
        return name.Length == 0 ? "belge" : name.Length <= 200 ? name : name[..150] + Path.GetExtension(name);
    }

    public static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    // Boşluk ve satır farkı içerik farkı sayılmaz
    public static string Normalize(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // Belgenin yeni sürümü: içeriği aynı kalan bölüme dokunulmaz (vektörü yeniden hesaplanmaz), başlığı aynı olan güncellenir,
    // yeni bölüm eklenir, belgeden çıkan bölüm kaldırılır.
    public static Change Diff(IReadOnlyList<Article> old, IReadOnlyList<Section> now)
    {
        var left = old.ToList();
        var unchanged = new List<Article>();
        var rest = new List<Section>();
        foreach (var s in now)
        {
            var same = left.FirstOrDefault(a => Normalize(a.Body) == Normalize(s.Body) && (a.SectionTitle ?? a.Title) == (s.Path ?? s.Title));
            if (same is null) { rest.Add(s); continue; }
            unchanged.Add(same); left.Remove(same);
        }
        var updated = new List<(Article, Section)>();
        var added = new List<Section>();
        foreach (var s in rest)
        {
            var match = left.FirstOrDefault(a => (a.SectionTitle ?? a.Title) == (s.Path ?? s.Title));
            if (match is null) { added.Add(s); continue; }
            updated.Add((match, s)); left.Remove(match);
        }
        return new Change(updated, unchanged, added, left);
    }
}

public class DocumentReader
{
    public record Result(JsonElement? Document, int Status, string? Error);

    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _cfg;
    private readonly ILogger<DocumentReader> _log;
    public DocumentReader(IHttpClientFactory http, IConfiguration cfg, ILogger<DocumentReader> log) { _http = http; _cfg = cfg; _log = log; }

    // Status 200: okundu; 422: dosya bozuk ya da desteklenmiyor (Error kullanıcıya gösterilebilir); 503: servis yok
    public async Task<Result> ReadAsync(byte[] data, string fileName, CancellationToken ct)
    {
        var url = _cfg["Rag:Url"];
        if (string.IsNullOrWhiteSpace(url)) return new(null, 503, "Doküman okuma servisi (RAG) kapalı.");
        try
        {
            using var content = new MultipartFormDataContent();
            var part = new ByteArrayContent(data);
            part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            content.Add(part, "file", fileName);
            var c = _http.CreateClient();
            c.Timeout = TimeSpan.FromSeconds(90);
            var resp = await c.PostAsync($"{url.TrimEnd('/')}/extract", content, ct);
            if ((int)resp.StatusCode == 422)
            {
                var err = await resp.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
                return new(null, 422, err.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : "Dosya okunamadı.");
            }
            if (!resp.IsSuccessStatusCode) return new(null, 503, "Doküman okunamadı.");
            return new(await resp.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct), 200, null);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            _log.LogWarning("Doküman okuma servisine ulaşılamadı: {Msg}", e.Message);
            return new(null, 503, "Doküman okuma servisine ulaşılamadı.");
        }
    }

    public static List<DocumentRules.Section> Sections(JsonElement doc) => doc.GetProperty("sections").EnumerateArray().Select(s =>
        new DocumentRules.Section(s.GetProperty("title").GetString() ?? "", s.GetProperty("body").GetString() ?? "",
            s.TryGetProperty("section", out var p) ? p.GetString() : null,
            s.TryGetProperty("page", out var n) && n.TryGetIntOrNull() is int page ? page : null)).ToList();
}

public static class JsonExtensions
{
    public static int? TryGetIntOrNull(this JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) ? n : null;
}
