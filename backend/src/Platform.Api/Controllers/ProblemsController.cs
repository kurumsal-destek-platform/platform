using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record CreateProblemRequest(string Title, string? Description, Guid[]? TicketIds, string? Category, string? Priority, Guid? OwnerId, bool FromRecurring = false);
public record UpdateProblemRequest(string? Title, string? Description, string? RootCause, string? Workaround, string? Status, string? Priority, Guid? OwnerId);
public record LinkTicketsRequest(Guid[] TicketIds);
public record ResolveProblemRequest(string Resolution, bool ResolveLinkedTickets = false);
public record ProblemSuggestionRequest(Guid[] TicketIds, string? Title);
public record ProblemWorkItemRequest(string ProjectKey, string? Type, Guid? AssigneeId);

// Problem kayıtları ve tekrarlayan sorun önerileri (destek ekibi). Aynı sorunu 10 kez çözmek yerine kök nedeni bulmak:
// öneri → problem kaydı → geçici çözüm bilgi bankasına → kalıcı çözüm projeye görev → çözülünce bağlı talepler kapanır.
[Route("api/problems")]
public class ProblemsController : ApiControllerBase
{
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _cfg;
    public ProblemsController(AppDbContext db, IHttpClientFactory http, IConfiguration cfg) : base(db) { _http = http; _cfg = cfg; }

    private static string Key(Problem p) => $"PRB-{p.Number}";

    private async Task<object> DtoAsync(Problem p, bool withTickets)
    {
        var names = await UserNamesAsync();
        var tickets = await Db.Tickets.Where(t => t.ProblemId == p.Id).OrderByDescending(t => t.CreatedAt)
            .Select(t => new { t.Id, t.Title, t.Status, t.ReporterId, t.CreatedAt }).ToListAsync();
        string? itemKey = p.WorkItemId is Guid w ? await Db.WorkItems.Where(x => x.Id == w).Select(x => x.Key).FirstOrDefaultAsync() : null;
        return new
        {
            p.Id, key = Key(p), p.Title, p.Description, p.RootCause, p.Workaround, p.Resolution, p.Status, p.Category, p.Priority, p.Source,
            p.OwnerId, ownerName = p.OwnerId is Guid o ? names.GetValueOrDefault(o) : null, p.CreatedAt, p.UpdatedAt, p.ResolvedAt,
            p.WorkItemId, workItemKey = itemKey, p.ArticleId,
            ticketCount = tickets.Count, openTicketCount = tickets.Count(t => Sla.OpenStatuses.Contains(t.Status)),
            people = tickets.Select(t => t.ReporterId).Distinct().Count(),
            tickets = withTickets ? tickets.Select(t => new { t.Id, t.Title, t.Status, t.CreatedAt, reporterName = names.GetValueOrDefault(t.ReporterId) }) : null,
        };
    }

    // Tekrarlayan sorun önerileri: henüz bir probleme bağlanmamış, benzer, farklı kişilerden gelen talepler
    [HttpGet("candidates")]
    public async Task<IActionResult> Candidates(int days = 30)
    {
        if (!IsSupport) return Forbidden("Bu ekran destek ekibi içindir.");
        days = Math.Clamp(days, 7, 180);
        var list = await Recurring.FindAsync(Db, _http, _cfg, Db.CurrentTenantId!.Value, days, HttpContext.RequestAborted);
        var allIds = list.SelectMany(c => c.TicketIds.Take(5)).ToList();   // sorguya düz liste olarak girsin
        var titles = await Db.Tickets.Where(t => allIds.Contains(t.Id)).Select(t => new { t.Id, t.Title, t.Status }).ToDictionaryAsync(t => t.Id);
        return Ok(list.Select(c => new
        {
            c.Title, c.Category, count = c.TicketIds.Count, c.People, c.Departments, c.First, c.Last, c.ThisWeek, c.LastWeek,
            trend = c.ThisWeek > c.LastWeek ? "up" : c.ThisWeek < c.LastWeek ? "down" : "flat",
            c.AvgResolutionHours, c.ResolutionNotes, c.Mode, ticketIds = c.TicketIds,
            c.Weekly, c.Spike, evidence = new { c.ErrorCodes, c.CommonTerms, c.Resolved },
            // Kaba maliyet: her talep bir destek emeği. Problemi çözmek bu tekrarı durdurur.
            sample = c.TicketIds.Take(5).Select(id => titles.TryGetValue(id, out var t) ? new { t.Id, t.Title, t.Status } : null),
        }));
    }

    // Kök neden + geçici çözüm önerisi. Sadece öneridir: probleme yazmak ve duyurmak destek ekibinin kararıdır.
    [HttpPost("suggestion")]
    public async Task<IActionResult> Suggest(ProblemSuggestionRequest req, CancellationToken ct)
    {
        if (!IsSupport) return Forbidden("Bu ekran destek ekibi içindir.");
        var wanted = (req.TicketIds ?? Array.Empty<Guid>()).Distinct().Take(3000).ToList();
        // Firma süzgeci burada: başka firmanın talep kimliği servise hiç gitmez
        var notes = await Db.Tickets.Where(t => wanted.Contains(t.Id)).Select(t => new AiSuggestions.Note(t.Id, t.ResolutionNote)).ToListAsync(ct);
        if (notes.Count == 0) return BadRequest(new { message = "Talep bulunamadı." });
        var title = Clean(req.Title?.Trim());
        if (title?.Length > 200) title = title[..200];
        var ids = notes.Select(n => n.TicketId).ToHashSet();
        var j = await AiSuggestions.PostAsync(_http, _cfg, "/recurring/suggestion",
            new { tenant_id = Db.CurrentTenantId.ToString(), ticket_ids = ids, title }, 60, ct);
        return Ok(j is null ? AiSuggestions.FromNotes(notes) : AiSuggestions.Read(j.Value, ids));
    }

    [HttpGet]
    public async Task<IActionResult> List(string? status)
    {
        if (!IsSupport) return Forbidden("Bu ekran destek ekibi içindir.");
        var q = Db.Problems.AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(p => p.Status == status);
        var list = await q.OrderBy(p => p.Status == ProblemStatus.Closed).ThenByDescending(p => p.UpdatedAt).Take(200).ToListAsync();
        var result = new List<object>();
        foreach (var p in list) result.Add(await DtoAsync(p, false));
        return Ok(result);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        if (!IsSupport) return Forbidden("Bu ekran destek ekibi içindir.");
        var p = await Db.Problems.FirstOrDefaultAsync(x => x.Id == id);
        return p is null ? NotFound() : Ok(await DtoAsync(p, true));
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateProblemRequest req)
    {
        if (!IsSupport) return Forbidden("Problem kaydını destek ekibi açar.");
        if (string.IsNullOrWhiteSpace(req.Title)) return BadRequest(new { message = "Başlık gerekli." });
        var next = (await Db.Problems.Select(p => (int?)p.Number).MaxAsync() ?? 0) + 1;
        var p = new Problem
        {
            TenantId = Db.CurrentTenantId!.Value, Number = next, Title = Clean(req.Title.Trim()), Description = Clean(req.Description),
            Category = req.Category ?? "Diğer", Priority = req.Priority ?? "Medium", OwnerId = req.OwnerId ?? Me, CreatedById = Me,
            Source = req.FromRecurring ? "recurring" : "manual",
        };
        Db.Problems.Add(p);
        var linked = await LinkAsync(p, req.TicketIds ?? Array.Empty<Guid>());
        if (req.Category is null && linked.Count > 0) p.Category = linked.GroupBy(t => t.Category).OrderByDescending(g => g.Count()).First().Key;
        await Db.SaveChangesAsync();
        return Ok(await DtoAsync(p, true));
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateProblemRequest req)
    {
        if (!IsSupport) return Forbidden("Problem kaydını destek ekibi düzenler.");
        var p = await Db.Problems.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (req.Status is not null && !ProblemStatus.All.Contains(req.Status)) return BadRequest(new { message = "Geçersiz durum." });
        if (req.Title is not null) p.Title = Clean(req.Title.Trim());
        if (req.Description is not null) p.Description = Clean(req.Description);
        if (req.RootCause is not null) p.RootCause = Clean(req.RootCause);
        if (req.Workaround is not null)
        {
            p.Workaround = Clean(req.Workaround);
            // Geçici çözüm yazılınca durum "bilinen hata" olur ve bağlı taleplerin sahiplerine duyurulur
            if (p.Status == ProblemStatus.Analysis) p.Status = ProblemStatus.KnownError;
            await NotifyLinkedAsync(p, "Sorununuz için geçici çözüm var", p.Workaround);
        }
        if (req.Priority is not null) p.Priority = req.Priority;
        if (req.OwnerId is not null) p.OwnerId = req.OwnerId;
        if (req.Status is not null) p.Status = req.Status;
        p.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        return Ok(await DtoAsync(p, true));
    }

    [HttpPost("{id:guid}/tickets")]
    public async Task<IActionResult> Link(Guid id, LinkTicketsRequest req)
    {
        if (!IsSupport) return Forbidden("Talepleri destek ekibi bağlar.");
        var p = await Db.Problems.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        await LinkAsync(p, req.TicketIds ?? Array.Empty<Guid>());
        p.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        return Ok(await DtoAsync(p, true));
    }

    [HttpDelete("{id:guid}/tickets/{ticketId:guid}")]
    public async Task<IActionResult> Unlink(Guid id, Guid ticketId)
    {
        if (!IsSupport) return Forbidden("Talepleri destek ekibi bağlar.");
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == ticketId && x.ProblemId == id);
        if (t is null) return NotFound();
        t.ProblemId = null;
        await Db.SaveChangesAsync();
        return NoContent();
    }

    // Kalıcı çözüm: problem projeye görev olur (o projenin yöneticisi yapabilir)
    [HttpPost("{id:guid}/work-item")]
    public async Task<IActionResult> ToWorkItem(Guid id, ProblemWorkItemRequest req)
    {
        var p = await Db.Problems.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (p.WorkItemId is not null) return Conflict(new { message = "Bu problem için zaten bir görev var." });
        var proj = await Db.Projects.FirstOrDefaultAsync(x => x.Key == (req.ProjectKey ?? "").ToUpper());
        if (proj is null) return NotFound(new { message = "Proje bulunamadı." });
        var me = await MembershipAsync(proj.Id);
        if (me is null || me.Role != ProjectRoles.Manager) return Forbidden("Görev açmak için o projenin yöneticisi olmalısınız.");
        var type = req.Type ?? "Bug";
        if (!WorkItemTypes.All.Contains(type) || type == "Epic") return BadRequest(new { message = "Geçersiz tür." });
        if (req.AssigneeId is Guid a && !await Db.ProjectMembers.AnyAsync(m => m.ProjectId == proj.Id && m.UserId == a))
            return BadRequest(new { message = "Atanan kişi proje üyesi değil." });
        var count = await Db.Tickets.CountAsync(t => t.ProblemId == p.Id);
        var people = await Db.Tickets.Where(t => t.ProblemId == p.Id).Select(t => t.ReporterId).Distinct().CountAsync();
        var maxRank = await Db.WorkItems.Where(w => w.ProjectId == proj.Id).Select(w => (int?)w.Rank).MaxAsync() ?? 0;
        var item = new WorkItem
        {
            TenantId = proj.TenantId, ProjectId = proj.Id, Key = $"{proj.Key}-{proj.NextItemNumber}", Type = type, Title = p.Title,
            Description = $"{p.Description}\n\nKök neden: {p.RootCause ?? "henüz belirlenmedi"}\nGeçici çözüm: {p.Workaround ?? "—"}\n\n— {Key(p)} probleminden: {count} talep, {people} kişi etkilendi.".Trim(),
            Priority = p.Priority, AssigneeId = req.AssigneeId, ReporterId = Me, Labels = new[] { "problem" }, Rank = maxRank + 1,
        };
        proj.NextItemNumber++;
        Db.WorkItems.Add(item);
        Events.Log(Db, Me, item, "created");
        p.WorkItemId = item.Id;
        p.UpdatedAt = DateTime.UtcNow;
        if (item.AssigneeId is Guid to)
            Events.Notify(Db, item.TenantId, to, Me, $"Size problem görevi atandı: {item.Key}", item.Title, Events.ItemLink(proj.Key, item.Key));
        await Db.SaveChangesAsync();
        return Ok(new { workItemId = item.Id, key = item.Key, link = Events.ItemLink(proj.Key, item.Key) });
    }

    // Geçici çözümü bilgi bankasına makale olarak koyar: asistan da bu cevabı verebilir
    [HttpPost("{id:guid}/publish-workaround")]
    public async Task<IActionResult> PublishWorkaround(Guid id)
    {
        if (!IsSupport) return Forbidden("Makaleyi destek ekibi yayınlar.");
        var p = await Db.Problems.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        if (string.IsNullOrWhiteSpace(p.Workaround)) return BadRequest(new { message = "Önce geçici çözümü yazın." });
        if (p.ArticleId is not null) return Conflict(new { message = "Geçici çözüm zaten yayınlandı; bilgi bankasından düzenleyebilirsiniz." });
        var title = $"Bilinen sorun: {p.Title}";
        if (title.Length > 200) title = title[..200];
        if (await Db.Articles.AnyAsync(a => a.Title.ToLower() == title.ToLower())) title = $"{title[..Math.Min(title.Length, 190)]} ({Key(p)})";
        var art = new Article
        {
            TenantId = p.TenantId, Title = title, Category = p.Category, CreatedBy = Me, Tags = new[] { "bilinen-sorun" },
            Body = $"{p.Description}\n\nGeçici çözüm:\n{p.Workaround}\n\nKalıcı çözüm üzerinde çalışılıyor ({Key(p)}).".Trim(),
        };
        if (art.Body.Length < 20) art.Body += "\n\nAyrıntı için destek ekibine yazın.";
        Db.Articles.Add(art);
        p.ArticleId = art.Id;
        p.UpdatedAt = DateTime.UtcNow;
        await Db.SaveChangesAsync();
        HttpContext.RequestServices.GetService<RagClient>()?.ReindexInBackground(p.TenantId);
        return Ok(new { articleId = art.Id, art.Title });
    }

    // Kalıcı çözüm bulundu: bağlı talep sahiplerine haber verilir, istenirse açık talepler çözüldü yapılır
    [HttpPost("{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id, ResolveProblemRequest req)
    {
        if (!IsSupport) return Forbidden("Problemi destek ekibi çözer.");
        if (string.IsNullOrWhiteSpace(req.Resolution)) return BadRequest(new { message = "Çözümü kısaca yazın." });
        var p = await Db.Problems.FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        p.Resolution = Clean(req.Resolution);
        p.Status = ProblemStatus.Resolved;
        p.ResolvedAt = DateTime.UtcNow;
        p.UpdatedAt = DateTime.UtcNow;
        await NotifyLinkedAsync(p, "Sorununuz kalıcı olarak çözüldü", p.Resolution);   // durum değişmeden önce: açık talepler
        var closed = 0;
        if (req.ResolveLinkedTickets)
        {
            var open = await Db.Tickets.Where(t => t.ProblemId == p.Id && Sla.OpenStatuses.Contains(t.Status)).ToListAsync();
            foreach (var t in open)
            {
                t.Status = TicketStatus.Resolved;
                t.ResolvedAt = DateTime.UtcNow;
                t.FirstResponseAt ??= DateTime.UtcNow;
                t.WaitingSince = null;
                t.ResolutionNote = $"{Key(p)} çözüldü: {p.Resolution}";
                closed++;
            }
        }
        await Db.SaveChangesAsync();
        return Ok(new { resolvedTickets = closed });
    }

    private async Task<List<Ticket>> LinkAsync(Problem p, Guid[] ids)
    {
        var list = ids.Length == 0 ? new List<Ticket>() : await Db.Tickets.Where(t => ids.Contains(t.Id)).ToListAsync();
        foreach (var t in list.Where(t => t.ProblemId != p.Id))
        {
            t.ProblemId = p.Id;
            Db.TicketMessages.Add(new TicketMessage
            {
                TenantId = t.TenantId, TicketId = t.Id, AuthorId = TicketIntake.System, Internal = true,
                Body = $"🔁 Bu talep {Key(p)} \"{p.Title}\" problemine bağlandı (tekrarlayan sorun).",
            });
        }
        return list;
    }

    private async Task NotifyLinkedAsync(Problem p, string title, string? body)
    {
        var reporters = await Db.Tickets.Where(t => t.ProblemId == p.Id && Sla.OpenStatuses.Contains(t.Status))
            .Select(t => new { t.Id, t.ReporterId, t.TenantId }).ToListAsync();
        foreach (var r in reporters)
        {
            Events.Notify(Db, r.TenantId, r.ReporterId, Me, title, $"{p.Title}: {body}", $"/tickets?open={r.Id}");
            Db.TicketMessages.Add(new TicketMessage { TenantId = r.TenantId, TicketId = r.Id, AuthorId = Me, Body = $"{title}.\n\n{body}" });
        }
    }
}
