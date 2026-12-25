using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

// Yönetici gösterge paneli: görev ve ticket özetleri, AI'nın engellediği ticket oranı
[Route("api/dashboard")]
public class DashboardController : ApiControllerBase
{
    public DashboardController(AppDbContext db) : base(db) { }

    [HttpGet("summary")]
    public async Task<IActionResult> Summary()
    {
        if (!IsManagerOrAdmin) return Forbidden("Gösterge panelini sadece yöneticiler görebilir.");
        // İçerik kişiye göre değişmez. 10 sn önbellek: aynı anda açan yöneticiler için 100.000 talep tek kez özetlenir (docs/YUK-TESTI.md)
        return Ok(await ShortCache.GetOrAddAsync($"dashboard:{Db.CurrentTenantId}", TimeSpan.FromSeconds(10), BuildAsync));
    }

    private async Task<object> BuildAsync()
    {
        var names = await UserNamesAsync();
        var now = DateTime.UtcNow;
        var items = await Db.WorkItems.Where(w => w.Type != "Epic").ToListAsync();
        // Talep özetleri veritabanında hesaplanır: 100.000 talepte bile tabloyu belleğe çekmez (docs/YUK-TESTI.md)
        var byStatusRows = await Db.Tickets.GroupBy(t => t.Status).Select(g => new { g.Key, N = g.Count() }).ToListAsync();
        var byStatusMap = byStatusRows.ToDictionary(x => x.Key, x => x.N);
        var byCategory = await Db.Tickets.GroupBy(t => t.Category).Select(g => new { category = g.Key, count = g.Count() })
            .OrderByDescending(x => x.count).ToListAsync();
        var ticketTotal = byStatusRows.Sum(x => x.N);
        var ticketOpen = ticketTotal - byStatusMap.GetValueOrDefault(TicketStatus.Resolved) - byStatusMap.GetValueOrDefault(TicketStatus.Closed);
        var feedback = await Db.KbFeedbacks.CountAsync(f => f.Solved);
        var avgRaw = await Db.Database.SqlQueryRaw<double?>(
            "SELECT AVG(EXTRACT(EPOCH FROM (\"ResolvedAt\" - \"CreatedAt\")) / 3600.0) AS \"Value\" FROM \"Tickets\" WHERE \"TenantId\" = {0} AND \"ResolvedAt\" IS NOT NULL",
            Db.CurrentTenantId ?? Guid.Empty).FirstOrDefaultAsync();
        double? avgHours = avgRaw is double a ? Math.Round(a, 1) : null;

        var projects = await Db.Projects.ToListAsync();
        var activeSprints = await Db.Sprints.Where(s => s.Status == SprintStatus.Active).ToListAsync();

        return new
        {
            workItems = new
            {
                total = items.Count,
                byStatus = WorkItemStatus.All.Select(s => new { status = s, count = items.Count(i => i.Status == s) }).ToList(),
                overdue = items.Count(i => i.DueDate < now && i.Status != WorkItemStatus.Done),
                unassigned = items.Count(i => i.AssigneeId == null && i.Status != WorkItemStatus.Done),
                byAssignee = items.Where(i => i.AssigneeId != null && i.Status != WorkItemStatus.Done)
                    .GroupBy(i => i.AssigneeId!.Value)
                    .Select(g => new { name = names.GetValueOrDefault(g.Key, "?"), open = g.Count(), points = g.Sum(i => i.StoryPoints ?? 0) })
                    .OrderByDescending(x => x.open).ToList(),
            },
            tickets = new
            {
                total = ticketTotal,
                open = ticketOpen,
                byStatus = TicketStatus.All.Select(s => new { status = s, count = byStatusMap.GetValueOrDefault(s) }).ToList(),
                byCategory,
                avgResolutionHours = avgHours,
            },
            selfService = new
            {
                solvedWithoutTicket = feedback,
                ticketsCreated = ticketTotal,
                // Kullanıcıların ne kadarı ticket açmadan sorununu çözdü
                deflectionRate = feedback + ticketTotal == 0 ? 0 : Math.Round(100.0 * feedback / (feedback + ticketTotal), 1),
            },
            projects = projects.Select(p =>
            {
                var pi = items.Where(i => i.ProjectId == p.Id).ToList();
                var sprint = activeSprints.FirstOrDefault(s => s.ProjectId == p.Id);
                var si = sprint is null ? new List<WorkItem>() : pi.Where(i => i.SprintId == sprint.Id).ToList();
                return new
                {
                    p.Key, p.Name,
                    total = pi.Count,
                    done = pi.Count(i => i.Status == WorkItemStatus.Done),
                    activeSprint = sprint is null ? null : new
                    {
                        sprint.Name, sprint.EndDate,
                        points = si.Sum(i => i.StoryPoints ?? 0),
                        donePoints = si.Where(i => i.Status == WorkItemStatus.Done).Sum(i => i.StoryPoints ?? 0),
                    },
                };
            }).ToList(),
        };
    }
}
