using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

public record ApprovalDecisionRequest(bool Approve, string? Note);
public record ApprovalTokenDecisionRequest(string Token, bool Approve, string? Note);

// Onaylar: "Onaylarım" ekranı, talep detayındaki onay geçmişi, e-postadaki bağlantıdan karar.
// E-posta bağlantısı giriş yapmadan karar verdirmez: bağlantı sadece hangi onay olduğunu gösterir, karar veren
// oturumdaki kişinin yetkisine bakılır (e-posta iletilse bile başkası onaylayamaz).
[Route("api")]
public class ApprovalsController : ApiControllerBase
{
    private readonly IEmailSender _mail;
    private readonly IConfiguration _cfg;

    public ApprovalsController(AppDbContext db, IEmailSender mail, IConfiguration cfg) : base(db) { _mail = mail; _cfg = cfg; }

    [HttpGet("approvals/mine")]
    public async Task<IActionResult> Mine(string status = "pending")
    {
        var role = MyRole;
        var q = Db.TicketApprovals.Where(a => a.ApproverId == Me || (a.ApproverRole != null && a.ApproverRole == role) || a.DecidedById == Me);
        q = status == "decided" ? q.Where(a => a.DecidedById == Me) : q.Where(a => a.Status == ApprovalState.Pending);
        var rows = await q.OrderByDescending(a => a.CreatedAt).Take(100).ToListAsync();
        var ticketIds = rows.Select(a => a.TicketId).Distinct().ToList();
        var tickets = await Db.Tickets.Where(t => ticketIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
        var typeIds = tickets.Values.Where(t => t.RequestTypeId != null).Select(t => t.RequestTypeId!.Value).Distinct().ToList();
        var types = await Db.RequestTypes.Where(r => typeIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name);
        var names = await UserNamesAsync();
        return Ok(rows.Where(a => tickets.ContainsKey(a.TicketId) && tickets[a.TicketId].ReporterId != Me).Select(a =>
        {
            var t = tickets[a.TicketId];
            return new
            {
                a.Id, a.TicketId, a.Step, a.Label, a.Status, a.Note, a.DecidedAt, a.CreatedAt,
                ticketTitle = t.Title, requester = names.GetValueOrDefault(t.ReporterId), typeName = t.RequestTypeId is Guid g ? types.GetValueOrDefault(g) : null,
                form = FormLines(t),
            };
        }));
    }

    [HttpGet("tickets/{id:guid}/approvals")]
    public async Task<IActionResult> ForTicket(Guid id)
    {
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFound();
        if (!IsSupport && t.ReporterId != Me && !t.Watchers.Contains(Me)) return NotFound();
        var rows = await Db.TicketApprovals.Where(a => a.TicketId == id).OrderBy(a => a.Step).ToListAsync();
        var names = await UserNamesAsync();
        return Ok(rows.Select(a => new
        {
            a.Id, a.Step, a.Label, a.Status, a.Note, a.DecidedAt,
            approver = a.ApproverId is Guid u ? names.GetValueOrDefault(u) : a.ApproverRole is string r ? RoleLabel(r) : null,
            decidedBy = a.DecidedById is Guid d ? names.GetValueOrDefault(d) : null,
            canDecide = Approvals.CanDecide(a, Me, MyRole, t.ReporterId),
        }));
    }

    [HttpPost("tickets/{id:guid}/approvals/{aid:guid}/decide")]
    public async Task<IActionResult> Decide(Guid id, Guid aid, ApprovalDecisionRequest req)
    {
        var a = await Db.TicketApprovals.FirstOrDefaultAsync(x => x.Id == aid && x.TicketId == id);
        return a is null ? NotFound() : await DecideCore(a, req.Approve, req.Note);
    }

    // E-postadaki bağlantının açtığı sayfa: hangi talep, hangi adım, karar verebilir miyim?
    [HttpGet("approvals/by-token")]
    public async Task<IActionResult> ByToken(string token)
    {
        var a = await FindByToken(token);
        if (a is null) return NotFound(new { message = "Bağlantı geçersiz ya da süresi dolmuş. Onaylarım sayfasından devam edebilirsiniz." });
        var t = await Db.Tickets.FirstAsync(x => x.Id == a.TicketId);
        var names = await UserNamesAsync();
        var type = t.RequestTypeId is Guid g ? await Db.RequestTypes.Where(r => r.Id == g).Select(r => r.Name).FirstOrDefaultAsync() : null;
        return Ok(new
        {
            approvalId = a.Id, ticketId = t.Id, a.Label, a.Status, ticketTitle = t.Title, requester = names.GetValueOrDefault(t.ReporterId),
            typeName = type, form = FormLines(t), canDecide = Approvals.CanDecide(a, Me, MyRole, t.ReporterId),
        });
    }

    [HttpPost("approvals/by-token")]
    public async Task<IActionResult> DecideByToken(ApprovalTokenDecisionRequest req)
    {
        var a = await FindByToken(req.Token);
        if (a is null) return NotFound(new { message = "Bağlantı geçersiz ya da süresi dolmuş." });
        return await DecideCore(a, req.Approve, req.Note);
    }

    private async Task<IActionResult> DecideCore(TicketApproval a, bool approve, string? note)
    {
        var t = await Db.Tickets.FirstOrDefaultAsync(x => x.Id == a.TicketId);
        if (t is null) return NotFound();
        if (a.Status != ApprovalState.Pending) return Conflict(new { message = "Bu onay adımında zaten karar verilmiş." });
        if (!Approvals.CanDecide(a, Me, MyRole, t.ReporterId)) return Forbidden("Bu talep için onay yetkiniz yok.");
        if (!approve && string.IsNullOrWhiteSpace(note)) return BadRequest(new { message = "Reddederken kısa bir gerekçe yazın; talep sahibi görecek." });
        var mails = await Approvals.DecideAsync(Db, _cfg, t, a, Me, approve, Clean(note));
        await Db.SaveChangesAsync();
        foreach (var m in mails) await _mail.SendAsync(m.To, m.Subject, m.Html);
        return Ok(new { ticketStatus = t.Status, t.ApprovalStatus });
    }

    private async Task<TicketApproval?> FindByToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var h = SessionCookies.Hash(token.Trim());
        var a = await Db.TicketApprovals.FirstOrDefaultAsync(x => x.TokenHash == h);
        return a is not null && a.TokenExpiresAt > DateTime.UtcNow ? a : null;
    }

    private static string[] FormLines(Ticket t)
    {
        var i = t.Description.IndexOf("— Form —", StringComparison.Ordinal);
        return i < 0 ? Array.Empty<string>() : t.Description[i..].Split('\n').Skip(1).Where(l => l.Length > 0).ToArray();
    }

    private static string RoleLabel(string r) => r switch { Roles.Admin => "Admin", Roles.Manager => "Yöneticiler", Roles.Agent => "Destek ekibi", _ => r };
}
