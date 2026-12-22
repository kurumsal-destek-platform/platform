using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

// SLA ihlali tahmini (docs/SLA-TAHMINI.md)
[ApiController]
[Authorize]
[Route("api/sla-risk")]
public class SlaRiskController : ApiControllerBase
{
    private readonly IConfiguration _cfg;
    private readonly IWebHostEnvironment _env;
    public SlaRiskController(AppDbContext db, IConfiguration cfg, IWebHostEnvironment env) : base(db) { _cfg = cfg; _env = env; }

    private bool IsStaff => MyRole is Roles.Agent or Roles.Manager or Roles.Admin;

    // Modelin durumu: ne zaman, kaç taleple eğitildi, test ölçümleri ve özelliklerin etkisi
    [HttpGet("model")]
    public async Task<IActionResult> Model()
    {
        if (!IsStaff) return Forbidden("Yetkiniz yok.");
        var m = await Db.SlaModels.OrderByDescending(x => x.TrainedAt).FirstOrDefaultAsync();
        if (m is null)
        {
            var tid = Db.CurrentTenantId ?? Guid.Empty;
            var rows = await SlaRisk.LoadRowsAsync(Db, tid, 20_000);
            return Ok(new
            {
                status = "yok",
                message = rows.Count < SlaRisk.MinSamples
                    ? $"Henüz model yok: eğitim için en az {SlaRisk.MinSamples} kapanmış talep gerekiyor (şu an {rows.Count})."
                    : "Henüz model yok. Eğitimi başlatabilirsiniz (her gece kendiliğinden de eğitilir).",
                samples = rows.Count, breaches = rows.Count(r => r.Breached), minSamples = SlaRisk.MinSamples,
            });
        }
        return Ok(new
        {
            status = "hazir", m.TrainedAt, m.Source, m.SampleCount,
            evaluation = JsonDocument.Parse(m.MetricsJson).RootElement,
        });
    }

    // Elle eğitim. kaynak=simulasyon: gerçek veri birikmeden modeli denemek için benzetim verisi
    // (sadece geliştirme ortamında ya da Ml:AllowSimulation=true ise; model kaydı "simulasyon" olarak işaretlenir)
    [HttpPost("train")]
    public async Task<IActionResult> Train([FromQuery] string? kaynak)
    {
        if (!IsManagerOrAdmin) return Forbidden("Sadece yöneticiler.");
        var tid = Db.CurrentTenantId ?? Guid.Empty;
        IReadOnlyList<SlaRisk.Row>? rows = null;
        var source = "elle";
        if (kaynak == "simulasyon")
        {
            if (!_env.IsDevelopment() && !_cfg.GetValue("Ml:AllowSimulation", false))
                return BadRequest(new { message = "Benzetim verisiyle eğitim canlı ortamda kapalı." });
            rows = SlaRiskSim.Generate(8000, seed: Environment.TickCount);
            source = "simulasyon";
        }
        var (saved, n, pos) = await SlaRisk.TrainAndSaveAsync(Db, tid, source, rows);
        if (saved is null)
            return BadRequest(new
            {
                message = $"Eğitim için yeterli veri yok: {n} talep, {pos} ihlal (en az {SlaRisk.MinSamples} talep ve her sınıftan {SlaRisk.MinEachClass} gerekir).",
                samples = n, breaches = pos,
            });
        return Ok(new { status = "hazir", saved.TrainedAt, saved.Source, saved.SampleCount, evaluation = JsonDocument.Parse(saved.MetricsJson).RootElement });
    }

    // Açık talepler, ihlal riskine göre: destek ekibi önce bunlara baksın
    [HttpGet("open")]
    public async Task<IActionResult> Open([FromQuery] int take = 30)
    {
        if (!IsStaff) return Forbidden("Yetkiniz yok.");
        var states = new[] { TicketStatus.Open, TicketStatus.Assigned, TicketStatus.InProgress, TicketStatus.Waiting };
        var list = await Db.Tickets.Where(t => states.Contains(t.Status) && t.SlaRisk != null)
            .OrderByDescending(t => t.SlaRisk).Take(Math.Clamp(take, 1, 100)).ToListAsync();
        var model = await SlaRisk.CurrentAsync(Db, Db.CurrentTenantId ?? Guid.Empty);
        var names = await UserNamesAsync();
        var result = new List<object>();
        foreach (var t in list)
        {
            var reasons = model is null ? Array.Empty<string>() : model.Reasons(await SlaRisk.RowForAsync(Db, t));
            result.Add(new
            {
                t.Id, t.Title, t.Priority, t.Category, t.Status, t.CreatedAt, t.ResolutionDueAt,
                assigneeName = t.AssigneeId is Guid a ? names.GetValueOrDefault(a) : null,
                risk = t.SlaRisk, high = model is not null && t.SlaRisk >= model.Threshold, reasons,
            });
        }
        return Ok(result);
    }
}
