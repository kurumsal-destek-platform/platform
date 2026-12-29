using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record AssignmentModeRequest(string Mode);
public record CapacityRequest(int? WeeklyCapacityPoints, string[]? Expertise);
public record AbsenceRequest(DateTime From, DateTime To, string? Reason);
public record DistributeItem(string ItemKey, Guid? UserId);
public record DistributeApplyRequest(DistributeItem[] Assignments);

// Akıllı görev atama uçları (docs/AKILLI-ATAMA.md)
[Route("api")]
public class AssignmentController : ApiControllerBase
{
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _cfg;
    public AssignmentController(AppDbContext db, IHttpClientFactory http, IConfiguration cfg) : base(db) { _http = http; _cfg = cfg; }

    private async Task<(WorkItem? item, Project? project, ProjectMember? me)> LoadAsync(string key)
    {
        var item = await Db.WorkItems.FirstOrDefaultAsync(w => w.Key == key.ToUpper());
        if (item is null) return (null, null, null);
        var p = await Db.Projects.FirstAsync(x => x.Id == item.ProjectId);
        return (item, p, await MembershipAsync(p.Id));
    }

    private static object Dto(AssignmentEngine.Result r, string source, string mode) => new
    {
        mode, source, decisive = r.Decisive, explanation = r.Explanation,
        autoRule = new { minScore = AssignmentEngine.AutoMinScore, minMargin = AssignmentEngine.AutoMinMargin },
        candidates = r.Ranked.Select(c => new
        {
            userId = c.Id, name = c.Name, score = c.Score,
            parts = new { experience = c.Experience, expertise = c.Expertise, load = c.Load, velocity = c.Velocity },
            openPoints = c.OpenPoints, capacity = c.Capacity, reasons = c.Reasons,
        }),
        eliminated = r.Out.Select(e => new { userId = e.Id, name = e.Name, reason = e.Reason }),
    };

    // İş penceresi: önerilen kişiler, puanları ve gerekçeleri
    [HttpGet("items/{key}/assignment-suggestions")]
    public async Task<IActionResult> Suggestions(string key)
    {
        var (item, p, me) = await LoadAsync(key);
        if (item is null || me is null) return NotFound();
        if (p!.AssignmentMode == AssignmentModes.Off) return Ok(new { mode = p.AssignmentMode, candidates = Array.Empty<object>(), eliminated = Array.Empty<object>(), explanation = "Bu projede akıllı atama kapalı." });
        var (similar, source) = await AssignmentEngine.SimilarAsync(Db, _http, _cfg, item, HttpContext.RequestAborted);
        var r = AssignmentEngine.Rank(AssignmentEngine.ItemOf(item), await AssignmentEngine.PeopleAsync(Db, p.Id, DateTime.UtcNow), similar);
        // Yöneticiye gösterilen öneri kayda geçer (ölçüm: kabul edildi mi?). Aynı iş için açık öneri varsa yenilenir.
        if (me.Role == ProjectRoles.Manager && item.AssigneeId is null && r.Best is not null)
        {
            var pending = await Db.AssignmentDecisions.Where(d => d.WorkItemId == item.Id && d.Outcome == AssignmentOutcomes.Pending).ToListAsync();
            Db.AssignmentDecisions.RemoveRange(pending);
            AssignmentEngine.Record(Db, item, r, AssignmentModes.Suggest, source);
            await Db.SaveChangesAsync();
        }
        return Ok(Dto(r, source, p.AssignmentMode));
    }

    // Otomatik atamayı geri al (atanmamışa döner; karar "geri alındı" olarak işaretlenir)
    [HttpPost("items/{key}/undo-auto-assign")]
    public async Task<IActionResult> UndoAuto(string key)
    {
        var (item, _, me) = await LoadAsync(key);
        if (item is null || me is null) return NotFound();
        if (me.Role != ProjectRoles.Manager) return Forbidden("Sadece proje yöneticisi.");
        if (item.AutoAssignedAt is null) return BadRequest(new { message = "Bu iş otomatik atanmamış." });
        var names = await UserNamesAsync();
        Events.Log(Db, Me, item, "assignee", "Atanan", item.AssigneeId is Guid o ? names.GetValueOrDefault(o) : null, null);
        var d = await Db.AssignmentDecisions.Where(x => x.WorkItemId == item.Id && x.Outcome == AssignmentOutcomes.Auto)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync();
        if (d is not null) { d.Outcome = AssignmentOutcomes.Undone; d.ChangedLater = true; d.DecidedById = Me; d.ResolvedAt = DateTime.UtcNow; }
        item.AssigneeId = null;
        item.AutoAssignedAt = null;
        item.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        return Ok(WorkItemsController.ToDto(item, names));
    }

    // Projenin atama modu: off / suggest / auto
    [HttpPut("projects/{key}/assignment-mode")]
    public async Task<IActionResult> SetMode(string key, AssignmentModeRequest req)
    {
        var p = await Db.Projects.FirstOrDefaultAsync(x => x.Key == key.ToUpper());
        if (p is null || await MembershipAsync(p.Id) is not { } me) return NotFound();
        if (me.Role != ProjectRoles.Manager) return Forbidden("Sadece proje yöneticisi.");
        if (!AssignmentModes.All.Contains(req.Mode)) return BadRequest(new { message = "Mod off, suggest ya da auto olmalı." });
        p.AssignmentMode = req.Mode;
        await Db.SaveChangesAsync();
        return Ok(new { p.Key, assignmentMode = p.AssignmentMode });
    }

    // Ekip yükü: kapasite, açık iş, izin, hız
    [HttpGet("projects/{key}/team-load")]
    public async Task<IActionResult> TeamLoad(string key)
    {
        var p = await Db.Projects.FirstOrDefaultAsync(x => x.Key == key.ToUpper());
        if (p is null || await MembershipAsync(p.Id) is null) return NotFound();
        var now = DateTime.UtcNow;
        var people = await AssignmentEngine.PeopleAsync(Db, p.Id, now);
        var ids = people.Select(x => x.Id).ToList();
        var upcoming = await Db.UserAbsences.Where(a => ids.Contains(a.UserId) && a.To >= now.Date)
            .OrderBy(a => a.From).Select(a => new { a.Id, a.UserId, a.From, a.To, a.Reason }).ToListAsync();
        return Ok(new
        {
            p.Key, assignmentMode = p.AssignmentMode, sprintWeeks = AssignmentEngine.SprintWeeks,
            members = people.OrderByDescending(x => (double)x.OpenPoints / AssignmentEngine.Capacity(x)).Select(x => new
            {
                userId = x.Id, x.Name, weeklyCapacity = x.WeeklyCapacity, capacity = AssignmentEngine.Capacity(x), openPoints = x.OpenPoints,
                loadPercent = (int)Math.Round(100.0 * x.OpenPoints / AssignmentEngine.Capacity(x)), onLeave = x.OnLeave,
                pointsPerWeek = Math.Round(x.PointsPerWeek, 1), expertise = x.Expertise,
                absences = upcoming.Where(a => a.UserId == x.Id),
            }),
        });
    }

    // Kişinin kapasitesi ve uzmanlıkları: kendisi, Admin ya da Manager değiştirir
    [HttpPut("users/{id:guid}/capacity")]
    public async Task<IActionResult> SetCapacity(Guid id, CapacityRequest req)
    {
        if (id != Me && !IsManagerOrAdmin) return Forbidden("Yetkiniz yok.");
        var u = await Db.Users.FirstOrDefaultAsync(x => x.Id == id);
        if (u is null) return NotFound();
        if (req.WeeklyCapacityPoints is int c)
        {
            if (c is < 0 or > 100) return BadRequest(new { message = "Haftalık kapasite 0–100 puan arasında olmalı." });
            u.WeeklyCapacityPoints = c;
        }
        if (req.Expertise is not null)
            u.Expertise = req.Expertise.Select(e => Clean(e).Trim()).Where(e => e.Length is > 0 and <= 40).Distinct(StringComparer.OrdinalIgnoreCase).Take(15).ToArray();
        await Db.SaveChangesAsync();
        return Ok(new { u.Id, u.WeeklyCapacityPoints, u.Expertise });
    }

    [HttpGet("users/{id:guid}/absences")]
    public async Task<IActionResult> Absences(Guid id)
    {
        if (id != Me && !IsManagerOrAdmin && !await SharesProjectAsync(id)) return Forbidden("Yetkiniz yok.");
        return Ok(await Db.UserAbsences.Where(a => a.UserId == id && a.To >= DateTime.UtcNow.Date.AddDays(-30))
            .OrderBy(a => a.From).Select(a => new { a.Id, a.From, a.To, a.Reason }).ToListAsync());
    }

    [HttpPost("users/{id:guid}/absences")]
    public async Task<IActionResult> AddAbsence(Guid id, AbsenceRequest req)
    {
        if (id != Me && !IsManagerOrAdmin) return Forbidden("Yetkiniz yok.");
        if (!await Db.Users.AnyAsync(u => u.Id == id)) return NotFound();
        var from = req.From.Date; var to = req.To.Date;
        if (to < from) return BadRequest(new { message = "Bitiş, başlangıçtan önce olamaz." });
        if ((to - from).TotalDays > 366) return BadRequest(new { message = "İzin en fazla bir yıl olabilir." });
        var a = new UserAbsence { UserId = id, From = DateTime.SpecifyKind(from, DateTimeKind.Utc), To = DateTime.SpecifyKind(to, DateTimeKind.Utc),
            Reason = string.IsNullOrWhiteSpace(req.Reason) ? "İzin" : Clean(req.Reason).Trim()[..Math.Min(60, Clean(req.Reason).Trim().Length)] };
        Db.UserAbsences.Add(a);
        await Db.SaveChangesAsync();
        return Ok(new { a.Id, a.From, a.To, a.Reason });
    }

    [HttpDelete("users/{id:guid}/absences/{absenceId:guid}")]
    public async Task<IActionResult> DeleteAbsence(Guid id, Guid absenceId)
    {
        if (id != Me && !IsManagerOrAdmin) return Forbidden("Yetkiniz yok.");
        var a = await Db.UserAbsences.FirstOrDefaultAsync(x => x.Id == absenceId && x.UserId == id);
        if (a is null) return NotFound();
        Db.UserAbsences.Remove(a);
        await Db.SaveChangesAsync();
        return NoContent();
    }

    private async Task<bool> SharesProjectAsync(Guid other)
    {
        var mine = Db.ProjectMembers.Where(m => m.UserId == Me).Select(m => m.ProjectId);
        return await Db.ProjectMembers.AnyAsync(m => m.UserId == other && mine.Contains(m.ProjectId));
    }

    // Atama kararlarının özeti: öneriler ne sıklıkla kabul ediliyor, otomatik atamalar geri alınıyor mu?
    [HttpGet("projects/{key}/assignment-stats")]
    public async Task<IActionResult> Stats(string key)
    {
        var p = await Db.Projects.FirstOrDefaultAsync(x => x.Key == key.ToUpper());
        if (p is null || await MembershipAsync(p.Id) is not { Role: ProjectRoles.Manager }) return NotFound();
        var ds = await Db.AssignmentDecisions.Where(d => d.ProjectId == p.Id).Select(d => new { d.Outcome, d.ChangedLater, d.Mode }).ToListAsync();
        int C(string o) => ds.Count(d => d.Outcome == o);
        var resolvedSuggest = C(AssignmentOutcomes.Accepted) + C(AssignmentOutcomes.Overridden);
        var autos = ds.Count(d => d.Mode == AssignmentModes.Auto && d.Outcome is AssignmentOutcomes.Auto or AssignmentOutcomes.Undone);
        return Ok(new
        {
            total = ds.Count, pending = C(AssignmentOutcomes.Pending), accepted = C(AssignmentOutcomes.Accepted),
            overridden = C(AssignmentOutcomes.Overridden), auto = C(AssignmentOutcomes.Auto), undone = C(AssignmentOutcomes.Undone),
            changedLater = ds.Count(d => d.ChangedLater),
            acceptanceRate = resolvedSuggest == 0 ? (double?)null : Math.Round((double)C(AssignmentOutcomes.Accepted) / resolvedSuggest, 3),
            autoKeptRate = autos == 0 ? (double?)null : Math.Round((double)ds.Count(d => d.Mode == AssignmentModes.Auto && d.Outcome == AssignmentOutcomes.Auto && !d.ChangedLater) / autos, 3),
        });
    }

    // Bir işin atama geçmişi (neden bu kişi?)
    [HttpGet("items/{key}/assignment-history")]
    public async Task<IActionResult> History(string key)
    {
        var (item, _, me) = await LoadAsync(key);
        if (item is null || me is null) return NotFound();
        var names = await UserNamesAsync();
        var list = await Db.AssignmentDecisions.Where(d => d.WorkItemId == item.Id).OrderByDescending(d => d.CreatedAt).Take(10).ToListAsync();
        return Ok(list.Select(d => new
        {
            d.Id, d.Mode, d.Outcome, d.CreatedAt, d.ResolvedAt, d.ChangedLater, d.Score, d.RunnerUpScore,
            recommended = d.RecommendedId is Guid r ? names.GetValueOrDefault(r) : null,
            finalAssignee = d.FinalAssigneeId is Guid f ? names.GetValueOrDefault(f) : null,
            decidedBy = d.DecidedById is Guid b ? names.GetValueOrDefault(b) : "Sistem",
            reasons = JsonSerializer.Deserialize<string[]>(d.Reasons),
        }));
    }

    private async Task<(Sprint? s, ProjectMember? me)> SprintAsync(Guid id)
    {
        var s = await Db.Sprints.FirstOrDefaultAsync(x => x.Id == id);
        return s is null ? (null, null) : (s, await MembershipAsync(s.ProjectId));
    }

    // "Sprinti dağıt" — önizleme: kimseye atanmaz; yönetici değiştirip /apply ile onaylar.
    [HttpPost("sprints/{id:guid}/distribute/preview")]
    public async Task<IActionResult> DistributePreview(Guid id)
    {
        var (s, me) = await SprintAsync(id);
        if (s is null || me is null) return NotFound();
        if (me.Role != ProjectRoles.Manager) return Forbidden("Sadece proje yöneticisi.");
        var rows = await SprintPlanning.DistributeAsync(Db, _http, _cfg, s, HttpContext.RequestAborted);
        // Öneriler kayda geçer; onaylanınca "kabul" ya da "değiştirildi" olarak kapanır
        var ids = rows.Select(r => r.Item.Id).ToList();
        Db.AssignmentDecisions.RemoveRange(await Db.AssignmentDecisions.Where(d => ids.Contains(d.WorkItemId) && d.Outcome == AssignmentOutcomes.Pending).ToListAsync());
        foreach (var r in rows) AssignmentEngine.Record(Db, r.Item, r.Result, "distribute", r.Source);
        await Db.SaveChangesAsync();
        var totals = rows.Where(r => r.AssigneeId != null).GroupBy(r => r.AssigneeId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Item.StoryPoints ?? AssignmentEngine.DefaultPoints));
        return Ok(new
        {
            sprintId = s.Id, items = rows.Select(r => new
            {
                itemKey = r.Item.Key, r.Item.Title, r.Item.Priority, points = r.Item.StoryPoints,
                userId = r.AssigneeId, name = r.Result.Best?.Name, score = r.Result.Best?.Score, reasons = r.Result.Best?.Reasons ?? (IReadOnlyList<string>)Array.Empty<string>(),
                alternatives = r.Result.Ranked.Skip(1).Take(2).Select(c => new { userId = c.Id, name = c.Name, score = c.Score }),
                note = r.AssigneeId is null ? r.Result.Explanation : null,
            }),
            addedLoad = totals.Select(kv => new { userId = kv.Key, points = kv.Value }),
            unassignable = rows.Count(r => r.AssigneeId is null),
        });
    }

    // Önizlemeyi (yöneticinin değişiklikleriyle) uygula
    [HttpPost("sprints/{id:guid}/distribute/apply")]
    public async Task<IActionResult> DistributeApply(Guid id, DistributeApplyRequest req)
    {
        var (s, me) = await SprintAsync(id);
        if (s is null || me is null) return NotFound();
        if (me.Role != ProjectRoles.Manager) return Forbidden("Sadece proje yöneticisi.");
        if (req.Assignments.Length > 500) return BadRequest(new { message = "Tek seferde en fazla 500 iş." });
        var members = (await Db.ProjectMembers.Where(m => m.ProjectId == s.ProjectId).Select(m => m.UserId).ToListAsync()).ToHashSet();
        var keys = req.Assignments.Select(a => a.ItemKey.ToUpper()).ToList();
        var items = await Db.WorkItems.Where(w => w.SprintId == s.Id && keys.Contains(w.Key)).ToDictionaryAsync(w => w.Key);
        var names = await UserNamesAsync();
        var done = 0;
        foreach (var a in req.Assignments)
        {
            if (a.UserId is not Guid uid || !items.TryGetValue(a.ItemKey.ToUpper(), out var w) || w.AssigneeId is not null) continue;
            if (!members.Contains(uid)) return BadRequest(new { message = $"{a.ItemKey}: atanan kişi proje üyesi değil." });
            await AssignmentEngine.OnAssignedAsync(Db, w, uid, Me);
            Events.Log(Db, Me, w, "assignee", "Atanan", null, names.GetValueOrDefault(uid));
            Events.Notify(Db, w.TenantId, uid, Me, $"{w.Key} size atandı", $"{w.Title} (sprint dağıtımı)", Events.ItemLink(w.Key.Split('-')[0], w.Key));
            w.AssigneeId = uid;
            w.UpdatedAt = DateTime.UtcNow;
            done++;
        }
        await Db.SaveChangesAsync();
        return Ok(new { assigned = done });
    }

    // Sprint riski (Monte Carlo): "%72 olasılıkla zamanında biter"
    [HttpGet("sprints/{id:guid}/forecast")]
    public async Task<IActionResult> Forecast(Guid id)
    {
        var (s, me) = await SprintAsync(id);
        if (s is null || me is null) return NotFound();
        var now = DateTime.UtcNow;
        var (f, why) = await SprintPlanning.ForecastAsync(Db, s, now);
        if (f is null) return Ok(new { available = false, message = why });
        var label = f.Probability >= 0.8 ? "Yolunda" : f.Probability >= 0.5 ? "Riskli" : "Yetişmesi zor";
        return Ok(new
        {
            available = true, probability = f.Probability, label,
            message = $"%{Math.Round(f.Probability * 100)} olasılıkla zamanında biter.",
            remainingPoints = f.Remaining, daysLeft = f.DaysLeft,
            p50Date = f.P50Days is int a ? now.Date.AddDays(a) : (DateTime?)null,
            p85Date = f.P85Days is int b ? now.Date.AddDays(b) : (DateTime?)null,
            historyDays = f.HistoryDays, meanPointsPerDay = f.MeanPerDay, simulations = f.Simulations,
            method = "Son 42 günün günlük bitirilen puanlarından rastgele örnekleme (bootstrap Monte Carlo), 10.000 senaryo",
        });
    }
}
