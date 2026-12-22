using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Tekrarlayan sorun tespiti: son N günde birbirine benzeyen, farklı kişilerden gelen talepleri gruplar.
// RAG servisi (/recurring, anlamsal kümeleme) varsa onu kullanır; yoksa ya da hata verirse kelime benzerliğiyle
// (TextSim) kendisi gruplar. İki yolda da istatistikler burada, veritabanından hesaplanır.
public static class Recurring
{
    public const int MinTickets = 4, MinPeople = 3;
    public const double Threshold = 0.38;

    public record TicketLite(Guid Id, string Title, string Description, string Category, Guid ReporterId, DateTime CreatedAt,
        DateTime? ResolvedAt, string? ResolutionNote);

    public record Candidate(string Title, string Category, List<Guid> TicketIds, int People, string[] Departments, DateTime First, DateTime Last,
        int ThisWeek, int LastWeek, double? AvgResolutionHours, string[] ResolutionNotes, string Mode);

    // Saf gruplama (test edilebilir)
    public static List<List<TicketLite>> Group(IReadOnlyList<TicketLite> tickets) =>
        TextSim.Cluster(tickets.OrderBy(t => t.CreatedAt).ToList(), t => TextSim.Vec(t.Title, t.Description), Threshold)
            .Where(g => g.Count >= MinTickets && g.Select(t => t.ReporterId).Distinct().Count() >= MinPeople)
            .ToList();

    public static Candidate Describe(List<TicketLite> g, Func<Guid, string?> department, DateTime now, string mode, string? title = null)
    {
        var central = TextSim.Central(g, t => TextSim.Vec(t.Title, t.Description));
        var weekAgo = now.AddDays(-7);
        var hours = g.Where(t => t.ResolvedAt is not null).Select(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalHours).ToList();
        return new Candidate(
            title ?? central.Title,
            g.GroupBy(t => t.Category).OrderByDescending(x => x.Count()).First().Key,
            g.OrderByDescending(t => t.CreatedAt).Select(t => t.Id).ToList(),
            g.Select(t => t.ReporterId).Distinct().Count(),
            g.Select(t => department(t.ReporterId)).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!).Distinct().OrderBy(d => d).ToArray(),
            g.Min(t => t.CreatedAt), g.Max(t => t.CreatedAt),
            g.Count(t => t.CreatedAt >= weekAgo), g.Count(t => t.CreatedAt < weekAgo && t.CreatedAt >= weekAgo.AddDays(-7)),
            hours.Count == 0 ? null : Math.Round(hours.Average(), 1),
            g.Where(t => !string.IsNullOrWhiteSpace(t.ResolutionNote)).Select(t => t.ResolutionNote!.Trim()).Distinct().Take(3).ToArray(),
            mode);
    }

    public static async Task<List<Candidate>> FindAsync(AppDbContext db, IHttpClientFactory http, IConfiguration cfg, Guid tenantId, int days, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddDays(-days);
        var tickets = await db.Tickets.Where(t => t.CreatedAt >= since && t.MergedIntoId == null && t.ProblemId == null && t.IncidentId == null)
            .Select(t => new TicketLite(t.Id, t.Title, t.Description, t.Category, t.ReporterId, t.CreatedAt, t.ResolvedAt, t.ResolutionNote))
            .ToListAsync(ct);
        var deps = await db.Users.Select(u => new { u.Id, u.Department }).ToDictionaryAsync(u => u.Id, u => u.Department, ct);
        string? Dep(Guid id) => deps.GetValueOrDefault(id);
        var now = DateTime.UtcNow;
        var byId = tickets.ToDictionary(t => t.Id);

        // 1) RAG: anlamsal kümeler (servis bu ucu sunmuyorsa ya da kapalıysa sessizce kelime benzerliğine düşer)
        if (!string.IsNullOrWhiteSpace(cfg["Rag:Url"]) && tickets.Count >= MinTickets)
        {
            try
            {
                var c = http.CreateClient();
                c.Timeout = TimeSpan.FromSeconds(20);
                var res = await c.PostAsJsonAsync($"{cfg["Rag:Url"]!.TrimEnd('/')}/recurring",
                    new { tenant_id = tenantId.ToString(), days, min_size = MinTickets, min_people = MinPeople }, ct);
                if (res.IsSuccessStatusCode)
                {
                    var json = await res.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
                    var list = new List<Candidate>();
                    foreach (var cl in json.GetProperty("clusters").EnumerateArray())
                    {
                        var g = cl.GetProperty("ticket_ids").EnumerateArray()
                            .Select(x => Guid.TryParse(x.GetString(), out var id) ? id : Guid.Empty)
                            .Where(byId.ContainsKey).Select(id => byId[id]).ToList();
                        if (g.Count >= MinTickets && g.Select(t => t.ReporterId).Distinct().Count() >= MinPeople)
                            list.Add(Describe(g, Dep, now, "semantic", cl.TryGetProperty("title", out var tt) ? tt.GetString() : null));
                    }
                    return list.OrderByDescending(x => x.TicketIds.Count).ToList();
                }
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException) { }
        }
        // 2) Kelime benzerliği
        return Group(tickets).Select(g => Describe(g, Dep, now, "keyword")).OrderByDescending(x => x.TicketIds.Count).ToList();
    }
}
