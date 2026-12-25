using System.Net.Http.Json;
using System.Text.Json;

namespace Platform.Api;

// RAG servisinin kök neden önerisi (/recurring/suggestion) ve sonuç özeti (/summarize) uçları.
// Servis kapalıysa öneri, taleplerdeki en sık çözüm notuna düşer; özet ise boş kalır (sayılar zaten ekrandadır).
public static class AiSuggestions
{
    public record Source(string Type, string Id, string Title, int? Count);
    public record Suggestion(string? RootCause, string Workaround, List<Source> Sources);
    public record Gap(string Topic, List<Guid> TicketIds);
    public record SuggestionResult(Suggestion? Suggestion, string? Message, string Mode, Gap? ArticleGap);
    public record Note(Guid TicketId, string? Text);
    public record SummaryGroup(string Key, int Count, double? Value);

    public const string NoSuggestion = "Öneri yok: bu sorun için çözüm notu ya da makale bulunamadı.";

    // Servis cevabı → sonuç. Kaynağı olmayan öneri gösterilmez; kimlikler sadece bu firmanın talepleri olabilir.
    public static SuggestionResult Read(JsonElement j, IReadOnlySet<Guid> allowed)
    {
        Suggestion? s = null;
        if (j.TryGetProperty("suggestion", out var se) && se.ValueKind == JsonValueKind.Object && Str(se, "workaround") is string w)
        {
            var sources = se.TryGetProperty("sources", out var arr) && arr.ValueKind == JsonValueKind.Array
                ? arr.EnumerateArray().Select(x => new Source(Str(x, "type") ?? "", Str(x, "id") ?? "", Str(x, "title") ?? "",
                    x.TryGetProperty("count", out var c) && c.TryGetInt32(out var n) ? n : null))
                    .Where(x => x.Type == "article" || (x.Type == "ticket" && Guid.TryParse(x.Id, out var id) && allowed.Contains(id))).ToList()
                : new List<Source>();
            if (sources.Count > 0) s = new Suggestion(Str(se, "root_cause"), w, sources);
        }
        Gap? gap = null;
        if (j.TryGetProperty("article_gap", out var g) && g.ValueKind == JsonValueKind.Object && Str(g, "topic") is string topic
            && g.TryGetProperty("ticketIds", out var ids) && ids.ValueKind == JsonValueKind.Array)
            gap = new Gap(topic, ids.EnumerateArray().Select(x => Guid.TryParse(x.GetString(), out var id) ? id : Guid.Empty).Where(allowed.Contains).ToList());
        return new SuggestionResult(s, s is null ? Str(j, "message") ?? NoSuggestion : null, s is null ? "none" : Str(j, "mode") ?? "model", gap);
    }

    // Yapay zekâ servisi yokken: en çok işe yaramış çözüm notu, olduğu gibi
    public static SuggestionResult FromNotes(IEnumerable<Note> notes)
    {
        var best = notes.Where(n => !string.IsNullOrWhiteSpace(n.Text)).GroupBy(n => n.Text!.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).FirstOrDefault();
        return best is null
            ? new SuggestionResult(null, NoSuggestion, "none", null)
            : new SuggestionResult(new Suggestion(null, best.Key, new() { new Source("ticket", best.First().TicketId.ToString(), "Çözüm notu", best.Count()) }), null, "extract", null);
    }

    public static async Task<JsonElement?> PostAsync(IHttpClientFactory http, IConfiguration cfg, string path, object body, int seconds, CancellationToken ct)
    {
        var url = cfg["Rag:Url"];
        if (string.IsNullOrWhiteSpace(url)) return null;
        try
        {
            var c = http.CreateClient();
            c.Timeout = TimeSpan.FromSeconds(seconds);
            var res = await c.PostAsJsonAsync($"{url.TrimEnd('/')}{path}", body, ct);
            return res.IsSuccessStatusCode ? await res.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct) : null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException) { return null; }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return null; }   // süre doldu
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } s ? s : null;
}
