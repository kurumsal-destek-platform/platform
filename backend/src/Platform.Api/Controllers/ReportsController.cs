using Microsoft.AspNetCore.Mvc;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

// Raporlar (Yönetici/Admin): ekranda tablo, "Excel olarak indir" ile .xlsx
[Route("api/reports")]
public class ReportsController : ApiControllerBase
{
    public ReportsController(AppDbContext db) : base(db) { }

    [HttpGet]
    public IActionResult Kinds()
    {
        if (!IsManagerOrAdmin) return Forbidden("Raporları sadece yöneticiler görebilir.");
        return Ok(Reports.Kinds.Select(k => new { key = k.Key, title = k.Title, description = k.Description }));
    }

    // from/to: yyyy-MM-dd (Türkiye günü, ikisi de dahil). format=xlsx → Excel dosyası
    [HttpGet("{kind}")]
    public async Task<IActionResult> Get(string kind, DateTime? from, DateTime? to, string? department, string? category,
        string? priority, Guid? assigneeId, string? format)
    {
        if (!IsManagerOrAdmin) return Forbidden("Raporları sadece yöneticiler görebilir.");
        var (start, end) = Reports.Range(from, to);
        if (!Reports.Kinds.Any(k => k.Key == kind)) return NotFound(new { message = "Böyle bir rapor yok." });
        // Rapor 60 sn önbellekte: aynı raporu açan yöneticiler veritabanını tekrar tekrar taramasın
        var filter = new ReportFilter(start, end, department, category, priority, assigneeId);
        var r = await ShortCache.GetOrAddAsync($"report:{Db.CurrentTenantId}:{kind}:{filter}", TimeSpan.FromSeconds(60),
            async () => (await Reports.BuildAsync(Db, kind, filter))!);

        if (string.Equals(format, "xlsx", StringComparison.OrdinalIgnoreCase))
        {
            var bytes = Xlsx.Build(r.Title, $"{r.Title} · {r.Period}", r.Columns, r.Rows);
            var file = $"ESENN-{kind}-{Reports.ToLocal(start):yyyyMMdd}-{Reports.ToLocal(end).AddDays(-1):yyyyMMdd}.xlsx";
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file);
        }
        return Ok(new
        {
            r.Title, r.Period,
            columns = r.Columns.Select(c => new { label = c.Label, type = c.Type.ToString().ToLowerInvariant() }),
            rows = r.Rows, total = r.Rows.Count,
        });
    }
}
