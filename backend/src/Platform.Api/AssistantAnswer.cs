using System.Text.Json;
using System.Text.Json.Nodes;
using Platform.Domain;

namespace Platform.Api;

// RAG cevabının backend tarafındaki yorumu (saf fonksiyonlar, birim testi var)
public static class AssistantAnswer
{
    public static readonly string[] Outcomes =
        { AssistantOutcome.Answered, AssistantOutcome.Insufficient, AssistantOutcome.NoSource, AssistantOutcome.Conflict, AssistantOutcome.Blocked, AssistantOutcome.Error };

    // Eski RAG sürümü outcome göndermezse answered/reason'dan çıkarılır
    public static string Outcome(JsonObject o)
    {
        var s = Text(o, "outcome");
        if (s is not null && Outcomes.Contains(s)) return s;
        if (Answered(o)) return AssistantOutcome.Answered;
        return Text(o, "reason") switch { "blocked" => AssistantOutcome.Blocked, "llm_no_info" => AssistantOutcome.Insufficient, _ => AssistantOutcome.NoSource };
    }

    public static bool Answered(JsonObject o) => o["answered"] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    public static string? Text(JsonObject o, string name) => o[name] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    // Cevabın dayandığı kaynaklar: (tür, kimlik). Kimliği okunamayan kaynak Guid.Empty olur, yani görülebilir sayılmaz.
    public static List<(string Type, Guid Id)> Sources(JsonObject o, string field = "sources") =>
        (o[field] as JsonArray ?? new JsonArray()).OfType<JsonObject>()
            .Select(s => (Text(s, "source_type") ?? "article", Guid.TryParse(Text(s, "source_id"), out var id) ? id : Guid.Empty)).ToList();

    // Geçmişte gösterilecek kısa kaynak listesi (metnin kendisi saklanmaz)
    public static string SourcesJson(JsonObject o) => JsonSerializer.Serialize((o["sources"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Take(10)
        .Select(s => new { source_id = Text(s, "source_id"), title = Text(s, "title"), source_type = Text(s, "source_type") ?? "article",
            section = Text(s, "section"), document_name = Text(s, "document_name"), page = s["page"] is JsonValue v && v.TryGetValue<int>(out var p) ? p : (int?)null }));

    public static double? Percentile(IReadOnlyCollection<int> values, double p)
    {
        if (values.Count == 0) return null;
        var sorted = values.OrderBy(x => x).ToList();
        return sorted[Math.Clamp((int)Math.Ceiling(p * sorted.Count) - 1, 0, sorted.Count - 1)];
    }
}
