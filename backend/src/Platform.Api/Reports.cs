using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Yönetici raporları: aynı veri hem ekranda (JSON) hem Excel'de. Filtreler: tarih aralığı (talebin açıldığı gün),
// departman (talebi açanın), kategori, öncelik, atanan kişi.
public record ReportFilter(DateTime From, DateTime To, string? Department, string? Category, string? Priority, Guid? AssigneeId);

public record ReportResult(string Title, string Period, List<Xlsx.Column> Columns, List<object?[]> Rows);

public static class Reports
{
    public static readonly (string Key, string Title, string Description)[] Kinds =
    {
        ("tickets", "Talep listesi", "Filtreye uyan bütün talepler, SLA ve memnuniyet bilgisiyle"),
        ("sla", "SLA uyumu", "Önceliğe göre yanıt ve çözüm süresi hedeflerine uyum"),
        ("categories", "Kategoriler", "Hangi konuda ne kadar talep geliyor, ne kadar sürede çözülüyor"),
        ("departments", "Departmanlar", "Hangi departman ne kadar destek alıyor"),
        ("agents", "Destek ekibi", "Kişi başına çözülen talep, süre, SLA ve memnuniyet"),
        ("volume", "Talep hacmi", "Günlük (90 günden uzun aralıkta haftalık) açılan ve çözülen talep"),
    };

    private sealed record Row(Guid Id, string Title, string Category, string Priority, string Status, Guid ReporterId, Guid? AssigneeId,
        DateTime CreatedAt, DateTime? ResolvedAt, DateTime? ResponseDueAt, DateTime? ResolutionDueAt, DateTime? FirstResponseAt, int? Csat);

    private static string Pr(string p) => p switch { "Low" => "Düşük", "Medium" => "Orta", "High" => "Yüksek", "Critical" => "Kritik", _ => p };
    private static int PrOrder(string p) => p switch { "Critical" => 0, "High" => 1, "Medium" => 2, "Low" => 3, _ => 4 };
    private static bool Done(Row r) => r.Status is TicketStatus.Resolved or TicketStatus.Closed && r.ResolvedAt is not null;
    private static double? Hours(Row r) => Done(r) ? Math.Round((r.ResolvedAt!.Value - r.CreatedAt).TotalHours, 1) : null;
    public static bool? ResponseMet(DateTime? due, DateTime? first) => due is null || first is null ? null : first <= due;
    public static bool? ResolutionMet(DateTime? due, DateTime? resolved) => due is null || resolved is null ? null : resolved <= due;
    private static double? Rate(IEnumerable<bool?> xs) { var l = xs.Where(x => x is not null).ToList(); return l.Count == 0 ? null : Math.Round(l.Count(x => x == true) / (double)l.Count, 4); }
    private static double? Avg(IEnumerable<double?> xs) { var l = xs.Where(x => x is not null).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : Math.Round(l.Average(), 1); }
    private static double? AvgI(IEnumerable<int?> xs) { var l = xs.Where(x => x is not null).Select(x => (double)x!.Value).ToList(); return l.Count == 0 ? null : Math.Round(l.Average(), 2); }

    public static async Task<ReportResult?> BuildAsync(AppDbContext db, string kind, ReportFilter f)
    {
        var meta = Kinds.FirstOrDefault(k => k.Key == kind);
        if (meta.Key is null) return null;

        var users = await db.Users.Select(u => new { u.Id, u.FullName, u.Department }).ToDictionaryAsync(u => u.Id);
        var q = db.Tickets.Where(t => t.CreatedAt >= f.From && t.CreatedAt < f.To && t.MergedIntoId == null);
        if (!string.IsNullOrWhiteSpace(f.Category)) q = q.Where(t => t.Category == f.Category);
        if (!string.IsNullOrWhiteSpace(f.Priority)) q = q.Where(t => t.Priority == f.Priority);
        if (f.AssigneeId is Guid aid) q = q.Where(t => t.AssigneeId == aid);
        if (!string.IsNullOrWhiteSpace(f.Department))
        {
            var ids = users.Values.Where(u => string.Equals(u.Department, f.Department, StringComparison.CurrentCultureIgnoreCase)).Select(u => u.Id).ToList();
            q = q.Where(t => ids.Contains(t.ReporterId));
        }
        var rows = (await q.OrderByDescending(t => t.CreatedAt)
            .Select(t => new { t.Id, t.Title, t.Category, t.Priority, t.Status, t.ReporterId, t.AssigneeId, t.CreatedAt, t.ResolvedAt, t.ResponseDueAt, t.ResolutionDueAt, t.FirstResponseAt, t.CsatRating })
            .Take(50_000).ToListAsync())
            .Select(t => new Row(t.Id, t.Title, t.Category, t.Priority, t.Status, t.ReporterId, t.AssigneeId, t.CreatedAt, t.ResolvedAt, t.ResponseDueAt, t.ResolutionDueAt, t.FirstResponseAt, t.CsatRating))
            .ToList();

        string Name(Guid? id) => id is Guid g && users.TryGetValue(g, out var u) ? u.FullName : "—";
        string Dep(Guid id) => users.TryGetValue(id, out var u) && !string.IsNullOrWhiteSpace(u.Department) ? u.Department! : "Belirtilmemiş";
        var period = $"{ToLocal(f.From):dd.MM.yyyy} – {ToLocal(f.To).AddDays(-1):dd.MM.yyyy}";
        var cols = new List<Xlsx.Column>();
        var outRows = new List<object?[]>();

        // Gruplanmış raporların ortak sütunları
        object?[] Agg(string label, List<Row> g) => new object?[]
        {
            label, g.Count, g.Count(r => !Done(r)), g.Count(Done), Avg(g.Select(Hours)),
            Rate(g.Select(r => ResponseMet(r.ResponseDueAt, r.FirstResponseAt ?? (Done(r) ? r.ResolvedAt : null)))),
            Rate(g.Where(Done).Select(r => ResolutionMet(r.ResolutionDueAt, r.ResolvedAt))),
            AvgI(g.Select(r => r.Csat)), g.Count(r => r.Csat is not null),
        };
        List<Xlsx.Column> AggCols(string first) => new()
        {
            new(first, Xlsx.Kind.Text, 26), new("Talep", Xlsx.Kind.Integer), new("Açık", Xlsx.Kind.Integer), new("Çözülen", Xlsx.Kind.Integer),
            new("Ort. çözüm (saat)", Xlsx.Kind.Number), new("Yanıt SLA uyumu", Xlsx.Kind.Percent), new("Çözüm SLA uyumu", Xlsx.Kind.Percent),
            new("Memnuniyet (1–5)", Xlsx.Kind.Number), new("Değerlendirme", Xlsx.Kind.Integer),
        };

        switch (kind)
        {
            case "tickets":
                cols = new()
                {
                    new("No", Xlsx.Kind.Text, 10), new("Başlık", Xlsx.Kind.Text, 48), new("Kategori"), new("Öncelik"), new("Durum", Xlsx.Kind.Text, 16),
                    new("Talep eden", Xlsx.Kind.Text, 20), new("Departman", Xlsx.Kind.Text, 16), new("Atanan", Xlsx.Kind.Text, 20),
                    new("Açılış", Xlsx.Kind.DateTime), new("Çözüm", Xlsx.Kind.DateTime), new("Çözüm (saat)", Xlsx.Kind.Number),
                    new("Yanıt SLA", Xlsx.Kind.Text, 11), new("Çözüm SLA", Xlsx.Kind.Text, 11), new("Memnuniyet", Xlsx.Kind.Integer),
                };
                static string? Met(bool? b) => b is null ? null : b.Value ? "Uydu" : "Aşıldı";
                outRows = rows.Select(r => new object?[]
                {
                    "#" + r.Id.ToString("N")[..8], r.Title, r.Category, Pr(r.Priority), Events.StatusLabel(r.Status), Name(r.ReporterId), Dep(r.ReporterId),
                    Name(r.AssigneeId), ToLocal(r.CreatedAt), r.ResolvedAt is DateTime rd ? ToLocal(rd) : null, Hours(r),
                    Met(ResponseMet(r.ResponseDueAt, r.FirstResponseAt ?? (Done(r) ? r.ResolvedAt : null))),
                    Met(Done(r) ? ResolutionMet(r.ResolutionDueAt, r.ResolvedAt) : null), r.Csat,
                }).ToList();
                break;
            case "sla":
                cols = AggCols("Öncelik");
                outRows = rows.GroupBy(r => r.Priority).OrderBy(g => PrOrder(g.Key)).Select(g => Agg(Pr(g.Key), g.ToList())).ToList();
                if (rows.Count > 0) outRows.Add(Agg("Toplam", rows));
                break;
            case "categories":
                cols = AggCols("Kategori");
                outRows = rows.GroupBy(r => r.Category).OrderByDescending(g => g.Count()).Select(g => Agg(g.Key, g.ToList())).ToList();
                break;
            case "departments":
                cols = AggCols("Departman");
                outRows = rows.GroupBy(r => Dep(r.ReporterId)).OrderByDescending(g => g.Count()).Select(g => Agg(g.Key, g.ToList())).ToList();
                break;
            case "agents":
                cols = AggCols("Destek uzmanı");
                outRows = rows.Where(r => r.AssigneeId is not null).GroupBy(r => r.AssigneeId!.Value)
                    .OrderByDescending(g => g.Count(Done)).Select(g => Agg(Name(g.Key), g.ToList())).ToList();
                var unassigned = rows.Where(r => r.AssigneeId is null).ToList();
                if (unassigned.Count > 0) outRows.Add(Agg("Atanmamış", unassigned));
                break;
            case "volume":
                var weekly = (f.To - f.From).TotalDays > 90;
                cols = new() { new(weekly ? "Hafta başı" : "Gün", Xlsx.Kind.Date), new("Açılan", Xlsx.Kind.Integer), new("Çözülen", Xlsx.Kind.Integer) };
                DateTime Bucket(DateTime utc)
                {
                    var d = ToLocal(utc).Date;
                    return weekly ? d.AddDays(-(((int)d.DayOfWeek + 6) % 7)) : d;
                }
                var opened = rows.GroupBy(r => Bucket(r.CreatedAt)).ToDictionary(g => g.Key, g => g.Count());
                var closedQ = db.Tickets.Where(t => t.ResolvedAt >= f.From && t.ResolvedAt < f.To && t.MergedIntoId == null);
                var resolvedTimes = await closedQ.Select(t => t.ResolvedAt!.Value).ToListAsync();
                var closed = resolvedTimes.GroupBy(Bucket).ToDictionary(g => g.Key, g => g.Count());
                for (var d = Bucket(f.From); d < ToLocal(f.To); d = d.AddDays(weekly ? 7 : 1))
                    outRows.Add(new object?[] { d, opened.GetValueOrDefault(d), closed.GetValueOrDefault(d) });
                break;
        }
        return new ReportResult(meta.Title, period, cols, outRows);
    }

    // Raporlar Türkiye saatiyle (UTC+3) gösterilir
    public static DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc.AddHours(3), DateTimeKind.Unspecified);

    public static (DateTime From, DateTime To) Range(DateTime? from, DateTime? to)
    {
        var end = (to ?? DateTime.UtcNow.Date).Date.AddDays(1);              // "to" günü dahil
        var start = (from ?? end.AddDays(-30)).Date;
        if (start >= end) start = end.AddDays(-1);
        if ((end - start).TotalDays > 366 * 2) start = end.AddDays(-366 * 2); // en fazla 2 yıl
        return (DateTime.SpecifyKind(start.AddHours(-3), DateTimeKind.Utc), DateTime.SpecifyKind(end.AddHours(-3), DateTimeKind.Utc));
    }
}
