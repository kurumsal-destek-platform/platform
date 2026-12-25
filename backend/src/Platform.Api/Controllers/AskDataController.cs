using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record AskDataRequest(string Question);
public record AskSummaryRequest(string[]? Chips, int Total, string? Metric, double? Value, string? GroupBy, AiSuggestions.SummaryGroup[]? Groups);

// Doğal dille arama ve rapor: "bu ay muhasebede SLA'yı aşan talepler", "geçen hafta kategoriye göre kaç talep geldi"
// Önce RAG'deki dil modeline (/parse-query) sorulur; yoksa Türkçe kurallarla çözülür. Her iki durumda da filtre
// beyaz listedeki alanlarla LINQ'a çevrilir (model SQL yazamaz). Çalışan sadece kendi taleplerinde arar.
[Route("api/ask-data")]
public class AskDataController : ApiControllerBase
{
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _cfg;
    public AskDataController(AppDbContext db, IHttpClientFactory http, IConfiguration cfg) : base(db) { _http = http; _cfg = cfg; }

    [HttpPost]
    public async Task<IActionResult> Ask(AskDataRequest req)
    {
        var question = Clean(req.Question?.Trim() ?? "");
        if (question.Length is < 3 or > 300) return BadRequest(new { message = "Sorunuzu 3–300 karakterle yazın." });

        var categories = await Db.Tickets.Select(t => t.Category).Distinct().ToListAsync();
        var users = await Db.Users.Where(u => u.IsActive).Select(u => new { u.Id, u.FullName, u.Department }).ToListAsync();
        var departments = users.Where(u => !string.IsNullOrWhiteSpace(u.Department)).Select(u => u.Department!).Distinct().ToList();
        var people = users.Select(u => new NlQuery.Person(u.Id, u.FullName)).ToList();

        var (f, mode) = await FromModelAsync(question, categories, departments, people) is NlFilter mf
            ? (mf, "model")
            : (NlQuery.Parse(question, DateTime.UtcNow, categories, departments, people), "rules");

        // Çalışan başkalarının taleplerini sorgulayamaz
        if (!IsSupport) { f.ReporterId = Me; f.AssigneeId = null; if (f.GroupBy is "assignee" or "department") f.GroupBy = null; }

        var q = Db.Tickets.Where(t => t.MergedIntoId == null);
        if (f.From is DateTime from) q = q.Where(t => t.CreatedAt >= from);
        if (f.To is DateTime to) q = q.Where(t => t.CreatedAt < to);
        if (f.Statuses.Count > 0) q = q.Where(t => f.Statuses.Contains(t.Status));
        if (f.Priorities.Count > 0) q = q.Where(t => f.Priorities.Contains(t.Priority));
        if (f.Categories.Count > 0) q = q.Where(t => f.Categories.Contains(t.Category));
        if (f.AssigneeId is Guid a) q = q.Where(t => t.AssigneeId == a);
        if (f.ReporterId is Guid r) q = q.Where(t => t.ReporterId == r);
        if (f.Unassigned) q = q.Where(t => t.AssigneeId == null);
        if (f.Departments.Count > 0)
        {
            var ids = users.Where(u => u.Department != null && f.Departments.Contains(u.Department)).Select(u => u.Id).ToList();
            q = q.Where(t => ids.Contains(t.ReporterId));
        }
        var rows = (await q.OrderByDescending(t => t.CreatedAt).Take(5000)
            .Select(t => new { t.Id, t.Title, t.Status, t.Priority, t.Category, t.ReporterId, t.AssigneeId, t.CreatedAt, t.ResolvedAt, t.ResolutionDueAt, t.CsatRating })
            .ToListAsync())
            .Select(t => new Hit(t.Id, t.Title, t.Status, t.Priority, t.Category, t.ReporterId, t.AssigneeId, t.CreatedAt, t.ResolvedAt, t.ResolutionDueAt, t.CsatRating))
            .ToList();
        var now = DateTime.UtcNow;
        if (f.SlaBreached) rows = rows.Where(t => Breached(t, now)).ToList();

        var names = users.ToDictionary(u => u.Id, u => u.FullName);
        var deps = users.ToDictionary(u => u.Id, u => u.Department ?? "Belirtilmemiş");
        var groups = f.GroupBy is null ? null : rows.GroupBy(t => GroupKey(f.GroupBy, t, names, deps))
            .Select(g => new { key = g.Key, count = g.Count(), value = Measure(f.Metric, g) })
            .OrderBy(g => f.GroupBy is "day" or "week" or "month" ? g.key : "")
            .ThenByDescending(g => f.GroupBy is "day" or "week" or "month" ? 0 : g.value ?? 0).ToList();

        return Ok(new
        {
            question, mode, understood = f.Understood,
            filter = new { f.DateLabel, f.From, f.To, f.Statuses, f.Priorities, f.Categories, f.Departments, f.AssigneeId, f.ReporterId, f.Unassigned, f.SlaBreached, f.GroupBy, f.Metric },
            chips = f.Chips, ignored = f.Ignored,
            total = rows.Count, value = Measure(f.Metric, rows), groups,
            tickets = rows.Take(50).Select(t => new
            {
                t.Id, t.Title, t.Status, t.Priority, t.Category, t.CreatedAt, t.ResolvedAt,
                reporterName = names.GetValueOrDefault(t.ReporterId), assigneeName = t.AssigneeId is Guid g ? names.GetValueOrDefault(g) : null,
            }),
        });
    }

    // Ekrandaki sonucun 2-3 cümlelik özeti. Ayrı uçtur: sonuç beklemeden görünür, özet arkadan gelir. Veritabanına bakmaz.
    [HttpPost("summary")]
    public async Task<IActionResult> Summary(AskSummaryRequest req, CancellationToken ct)
    {
        string Cut(string? s) => s is null ? "" : s.Length > 200 ? s[..200] : s;
        var metric = req.Metric is "avg_resolution_hours" or "csat" ? req.Metric : "count";
        var j = await AiSuggestions.PostAsync(_http, _cfg, "/summarize", new
        {
            tenant_id = Db.CurrentTenantId.ToString(), chips = (req.Chips ?? Array.Empty<string>()).Take(20).Select(Cut), total = Math.Max(0, req.Total),
            metric, value = metric == "count" ? null : req.Value, group_by = req.GroupBy is { Length: <= 30 } ? req.GroupBy : null,
            groups = (req.Groups ?? Array.Empty<AiSuggestions.SummaryGroup>()).Where(g => g.Count >= 0).Take(200)
                .Select(g => new { key = Cut(g.Key), count = g.Count, value = metric == "count" ? null : g.Value }),
        }, 40, ct);
        var summary = j is JsonElement e && e.TryGetProperty("summary", out var s) ? s.GetString() : null;
        return Ok(new { summary, mode = summary is null ? null : j!.Value.TryGetProperty("mode", out var m) ? m.GetString() : null });
    }

    private record Hit(Guid Id, string Title, string Status, string Priority, string Category, Guid ReporterId, Guid? AssigneeId,
        DateTime CreatedAt, DateTime? ResolvedAt, DateTime? ResolutionDueAt, int? CsatRating);

    private static bool Breached(Hit t, DateTime now) =>
        t.ResolutionDueAt is DateTime d && t.Status is not (TicketStatus.Waiting or TicketStatus.PendingApproval) && (t.ResolvedAt ?? now) > d;

    private static double? Measure(string metric, IEnumerable<Hit> g)
    {
        var l = g.ToList();
        switch (metric)
        {
            case "avg_resolution_hours":
                var hs = l.Where(t => t.ResolvedAt is not null).Select(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalHours).ToList();
                return hs.Count == 0 ? null : Math.Round(hs.Average(), 1);
            case "csat":
                var cs = l.Where(t => t.CsatRating is not null).Select(t => (double)t.CsatRating!.Value).ToList();
                return cs.Count == 0 ? null : Math.Round(cs.Average(), 2);
            default:
                return l.Count;
        }
    }

    private static string GroupKey(string groupBy, Hit t, Dictionary<Guid, string> names, Dictionary<Guid, string> deps)
    {
        var local = (t.CreatedAt + NlQuery.TrOffset).Date;
        return groupBy switch
        {
            "category" => t.Category,
            "department" => deps.GetValueOrDefault(t.ReporterId) ?? "Belirtilmemiş",
            "assignee" => t.AssigneeId is Guid g ? names.GetValueOrDefault(g) ?? "—" : "Atanmamış",
            "priority" => t.Priority,
            "status" => Events.StatusLabel(t.Status),
            "day" => local.ToString("yyyy-MM-dd"),
            "week" => local.AddDays(-(((int)local.DayOfWeek + 6) % 7)).ToString("yyyy-MM-dd"),
            "month" => local.ToString("yyyy-MM"),
            _ => "",
        };
    }

    // RAG /parse-query: model aynı alanları JSON olarak döner. Uç yoksa / hata verirse null → kurallar.
    private async Task<NlFilter?> FromModelAsync(string question, List<string> categories, List<string> departments, List<NlQuery.Person> people)
    {
        var url = _cfg["Rag:Url"];
        if (string.IsNullOrWhiteSpace(url)) return null;
        try
        {
            var c = _http.CreateClient();
            c.Timeout = TimeSpan.FromSeconds(8);
            var res = await c.PostAsJsonAsync($"{url.TrimEnd('/')}/parse-query", new
            {
                tenant_id = Db.CurrentTenantId.ToString(), question, now = DateTime.UtcNow, categories, departments,
                people = people.Select(p => new { id = p.Id, name = p.FullName }),
            }, HttpContext.RequestAborted);
            if (!res.IsSuccessStatusCode) return null;
            var j = await res.Content.ReadFromJsonAsync<JsonElement>();
            if (!j.TryGetProperty("filter", out var fe) || (j.TryGetProperty("confidence", out var cf) && cf.GetDouble() < 0.5)) return null;
            var f = new NlFilter();
            string[] Arr(string k) => fe.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : Array.Empty<string>();
            // Beyaz liste: model listede olmayan değer uyduramaz
            f.Statuses.AddRange(Arr("status").Where(s => TicketStatus.All.Contains(s) || s == TicketStatus.PendingApproval));
            f.Priorities.AddRange(Arr("priority").Where(p => p is "Low" or "Medium" or "High" or "Critical"));
            f.Categories.AddRange(Arr("category").Where(categories.Contains));
            f.Departments.AddRange(Arr("department").Where(departments.Contains));
            if (fe.TryGetProperty("created_from", out var cfr) && cfr.TryGetDateTime(out var from)) f.From = from.ToUniversalTime();
            if (fe.TryGetProperty("created_to", out var cto) && cto.TryGetDateTime(out var to)) f.To = to.ToUniversalTime();
            if (fe.TryGetProperty("assignee", out var asg) && Guid.TryParse(asg.GetString(), out var aid) && people.Any(p => p.Id == aid)) f.AssigneeId = aid;
            if (fe.TryGetProperty("reporter", out var rep) && Guid.TryParse(rep.GetString(), out var rid) && people.Any(p => p.Id == rid)) f.ReporterId = rid;
            f.SlaBreached = fe.TryGetProperty("sla_breached", out var sb) && sb.ValueKind == JsonValueKind.True;
            f.Unassigned = fe.TryGetProperty("unassigned", out var un) && un.ValueKind == JsonValueKind.True;
            var gb = j.TryGetProperty("group_by", out var g) ? g.GetString() : null;
            f.GroupBy = gb is "category" or "department" or "assignee" or "priority" or "status" or "day" or "week" or "month" ? gb : null;
            var m = j.TryGetProperty("metric", out var me) ? me.GetString() : null;
            f.Metric = m is "avg_resolution_hours" or "csat" ? m : "count";
            if (j.TryGetProperty("chips", out var ch) && ch.ValueKind == JsonValueKind.Array) f.Chips.AddRange(ch.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).Take(10));
            if (j.TryGetProperty("ignored", out var ig) && ig.ValueKind == JsonValueKind.Array) f.Ignored.AddRange(ig.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).Take(10));
            return f;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or FormatException) { return null; }
    }
}
