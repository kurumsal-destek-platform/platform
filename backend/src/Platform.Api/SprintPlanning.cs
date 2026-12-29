using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Sprint planlama: "sprinti dağıt" (atanmamış işleri yük güncellenerek paylaştırır) ve
// Monte Carlo ile sprint riski ("%72 olasılıkla zamanında biter"). docs/AKILLI-ATAMA.md
public static class SprintPlanning
{
    public static readonly Dictionary<string, int> PriorityOrder = new() { ["Critical"] = 0, ["High"] = 1, ["Medium"] = 2, ["Low"] = 3 };

    public sealed record PlanRow(WorkItem Item, AssignmentEngine.Result Result, Guid? AssigneeId, string Source);

    // Sırayla: önce acil ve büyük işler; her atamadan sonra o kişinin yükü artar (bir sonraki iş için kapasite düşer)
    public static async Task<List<PlanRow>> DistributeAsync(AppDbContext db, IHttpClientFactory http, IConfiguration cfg, Sprint sprint, CancellationToken ct = default)
    {
        var items = await db.WorkItems.Where(w => w.SprintId == sprint.Id && w.AssigneeId == null && w.Status != WorkItemStatus.Done && w.Type != "Epic")
            .ToListAsync(ct);
        items = items.OrderBy(w => PriorityOrder.GetValueOrDefault(w.Priority, 2))
            .ThenByDescending(w => w.StoryPoints ?? AssignmentEngine.DefaultPoints).ThenBy(w => w.Rank).ToList();
        var extra = new Dictionary<Guid, int>();
        var rows = new List<PlanRow>();
        foreach (var w in items)
        {
            var (similar, source) = await AssignmentEngine.SimilarAsync(db, http, cfg, w, ct);
            var people = await AssignmentEngine.PeopleAsync(db, sprint.ProjectId, DateTime.UtcNow, extra);
            var r = AssignmentEngine.Rank(AssignmentEngine.ItemOf(w), people, similar);
            var pick = r.Best?.Id;
            if (pick is Guid g) extra[g] = extra.GetValueOrDefault(g) + (w.StoryPoints ?? AssignmentEngine.DefaultPoints);
            rows.Add(new PlanRow(w, r, pick, source));
        }
        return rows;
    }

    // ---- Monte Carlo
    public sealed record Forecast(double Probability, int? P50Days, int? P85Days, double Remaining, int DaysLeft, int HistoryDays,
        double MeanPerDay, int Simulations);

    // history: son N günün her biri için ekibin bitirdiği puan (iş olmayan günler 0 dahil).
    // Her senaryo: kalan her gün için geçmişten rastgele bir gün çekilir (bootstrap); toplam kalan işi karşılıyorsa "zamanında".
    public static Forecast Simulate(IReadOnlyList<double> history, double remaining, int daysLeft, int simulations = 10_000, int seed = 12345, int maxDays = 180)
    {
        if (remaining <= 0) return new Forecast(1, 0, 0, 0, daysLeft, history.Count, history.Count == 0 ? 0 : history.Average(), 0);
        var rnd = new Random(seed);
        var onTime = 0;
        var finish = new int[simulations];
        for (var s = 0; s < simulations; s++)
        {
            double done = 0;
            var day = 0;
            while (done < remaining && day < maxDays)
            {
                done += history[rnd.Next(history.Count)];
                day++;
            }
            finish[s] = done >= remaining ? day : int.MaxValue;
            if (done >= remaining && day <= daysLeft) onTime++;
        }
        Array.Sort(finish);
        int? Pct(double q) { var v = finish[(int)Math.Min(simulations - 1, Math.Floor(q * simulations))]; return v == int.MaxValue ? null : v; }
        return new Forecast(Math.Round((double)onTime / simulations, 3), Pct(0.5), Pct(0.85), remaining, daysLeft, history.Count,
            Math.Round(history.Average(), 2), simulations);
    }

    public static async Task<(Forecast? f, string? why)> ForecastAsync(AppDbContext db, Sprint sprint, DateTime now, int seed = 12345)
    {
        var items = await db.WorkItems.Where(w => w.SprintId == sprint.Id && w.Type != "Epic").ToListAsync();
        var remaining = items.Where(w => w.Status != WorkItemStatus.Done).Sum(w => w.StoryPoints ?? AssignmentEngine.DefaultPoints);
        var end = sprint.EndDate ?? now.AddDays(14);
        var daysLeft = Math.Max(0, (int)Math.Ceiling((end.Date - now.Date).TotalDays));
        // Geçmiş: projenin son 42 gündeki günlük bitirdiği puan
        var from = now.Date.AddDays(-42);
        var done = await db.WorkItems.Where(w => w.ProjectId == sprint.ProjectId && w.DoneAt >= from && w.Type != "Epic")
            .Select(w => new { w.DoneAt, P = w.StoryPoints ?? AssignmentEngine.DefaultPoints }).ToListAsync();
        if (done.Count < 3) return (null, $"Tahmin için yeterli geçmiş yok: son 6 haftada {done.Count} iş bitmiş (en az 3 gerekir).");
        var history = Enumerable.Range(0, 42).Select(i => (double)done.Where(d => d.DoneAt!.Value.Date == from.AddDays(i)).Sum(d => d.P)).ToList();
        return (Simulate(history, remaining, daysLeft, seed: seed), null);
    }
}
