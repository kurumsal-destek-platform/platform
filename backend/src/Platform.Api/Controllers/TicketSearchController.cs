using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record TicketSemanticSearchRequest(string? Query, string[]? Status = null, string[]? Category = null, string[]? Priority = null,
    DateTime? From = null, DateTime? To = null, bool ResolvedOnly = false, int Limit = 20);

// Geçmiş taleplerde anlamla arama: "plotter çizimi yarıda bırakıyor" → aynı sorunu yaşamış talepler ve çözüm notları.
// Cümledeki tarih/durum/kategori ifadeleri de süzgeç olur ("geçen ay çözülen yazıcı sorunları"); açıkça verilen süzgeç önceliklidir.
// Yetki burada uygulanır: çalışan yalnızca kendi taleplerinde arar. Servisin döndürdüğü kimlikler yeniden süzülerek okunur.
[Route("api/tickets/search/semantic")]
public class TicketSearchController : ApiControllerBase
{
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _cfg;
    public TicketSearchController(AppDbContext db, IHttpClientFactory http, IConfiguration cfg) : base(db) { _http = http; _cfg = cfg; }

    [HttpPost]
    public async Task<IActionResult> Search(TicketSemanticSearchRequest req, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var query = PiiShield.Mask((req.Query ?? "").Trim()).Text;
        if (query.Length is < 3 or > 300) return BadRequest(new { message = "Aramak istediğinizi 3–300 karakterle yazın." });
        if ((req.Status?.Length ?? 0) > 20 || (req.Category?.Length ?? 0) > 50 || (req.Priority?.Length ?? 0) > 10) return BadRequest(new { message = "Çok fazla süzgeç." });
        if (req.From is DateTime a && req.To is DateTime b && a > b) return BadRequest(new { message = "Başlangıç tarihi bitişten sonra olamaz." });
        var limit = Math.Clamp(req.Limit, 1, 50);

        var categories = await Db.Tickets.Select(t => t.Category).Distinct().ToListAsync(ct);
        var nl = NlQuery.Parse(query, DateTime.UtcNow, categories, Array.Empty<string>(), Array.Empty<NlQuery.Person>());
        string[]? Pick(string[]? given, List<string> found) => given is { Length: > 0 } ? given : found.Count > 0 ? found.ToArray() : null;
        var status = Pick(req.Status, nl.Statuses);
        var priority = Pick(req.Priority, nl.Priorities);
        // Cümledeki "yazıcı" gibi bir kelimeden çıkan kategori süzgeç yapılmaz: yanlış kategoriyle açılmış talep kaçmasın
        var category = req.Category is { Length: > 0 } ? req.Category : null;
        var from = Utc(req.From) ?? nl.From;
        var to = Utc(req.To) ?? nl.To;

        var q = Db.Tickets.Where(t => t.MergedIntoId == null && t.RedactedAt == null);
        if (!IsSupport) q = q.Where(t => t.ReporterId == Me);
        if (status is not null) q = q.Where(t => status.Contains(t.Status));
        if (category is not null) q = q.Where(t => category.Contains(t.Category));
        if (priority is not null) q = q.Where(t => priority.Contains(t.Priority));
        if (from is DateTime f) q = q.Where(t => t.CreatedAt >= f);
        if (to is DateTime u) q = q.Where(t => t.CreatedAt < u);
        if (req.ResolvedOnly) q = q.Where(t => t.ResolutionNote != null && t.ResolutionNote != "");

        var hits = new List<(Guid Id, double Score, double? Similarity, string[] Codes)>();
        var mode = "keyword";
        var j = await AiSuggestions.PostAsync(_http, _cfg, "/search-tickets", new
        {
            tenant_id = Db.CurrentTenantId.ToString(), query, limit,
            filters = new { status, category, priority, created_from = from, created_to = to, reporter_id = IsSupport ? null : Me.ToString(), resolved_only = req.ResolvedOnly },
        }, 15, ct);
        if (j is JsonElement e && e.TryGetProperty("results", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            mode = e.TryGetProperty("mode", out var m) ? m.GetString() ?? "semantic" : "semantic";
            foreach (var x in arr.EnumerateArray())
                if (Guid.TryParse(x.GetProperty("id").GetString(), out var id))
                    hits.Add((id, x.GetProperty("score").GetDouble(), x.TryGetProperty("similarity", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetDouble() : null,
                        x.TryGetProperty("matched_codes", out var c) ? c.EnumerateArray().Select(k => k.GetString() ?? "").ToArray() : Array.Empty<string>()));
        }
        else
        {
            // Yapay zekâ servisi kapalı: kelime benzerliği
            var v = TextSim.Vec(query);
            hits = (await q.OrderByDescending(t => t.CreatedAt).Take(3000).Select(t => new { t.Id, t.Title, t.Description }).ToListAsync(ct))
                .Select(t => (t.Id, sim: TextSim.Coverage(v, TextSim.Vec(t.Title, t.Description)))).Where(x => x.sim >= 0.5)
                .OrderByDescending(x => x.sim).Take(limit).Select(x => (x.Id, Math.Round(x.sim, 3), (double?)null, Array.Empty<string>())).ToList();
        }

        var ids = hits.Select(h => h.Id).ToList();
        var rows = await q.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);   // yetki ve süzgeç burada yeniden uygulanır
        var names = IsSupport ? await UserNamesAsync() : new();
        return Ok(new
        {
            query, mode, total = rows.Count, tookMs = sw.ElapsedMilliseconds,
            filters = new { status, category, priority, from, to, req.ResolvedOnly, dateLabel = nl.DateLabel },
            results = hits.Where(h => rows.ContainsKey(h.Id)).Select(h =>
            {
                var t = rows[h.Id];
                return new
                {
                    t.Id, t.Title, t.Status, t.Priority, t.Category, t.CreatedAt, t.ResolvedAt, snippet = TextUtil.Snip(t.Description, 200),
                    resolution = string.IsNullOrWhiteSpace(t.ResolutionNote) ? null : t.ResolutionNote,
                    reporterName = names.GetValueOrDefault(t.ReporterId), t.ProblemId, score = h.Score, h.Similarity, matchedCodes = h.Codes,
                };
            }),
        });
    }

    private static DateTime? Utc(DateTime? d) => d is not DateTime x ? null : x.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(x, DateTimeKind.Utc) : x.ToUniversalTime();
}
