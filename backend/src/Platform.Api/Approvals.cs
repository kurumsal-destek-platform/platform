using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Onay akışı. Talep onay isteyen bir türdeyse "onay bekleniyor" durumunda açılır, SLA durur ve destek ekibine
// düşmez. Adımlar sırayla ilerler; hepsi onaylanınca talep normal kuyruğa girer, biri reddederse kapanır.
public static class Approvals
{
    public static readonly TimeSpan LinkLife = TimeSpan.FromDays(7);

    public record Mail(string To, string Subject, string Html);
    public record UserLite(Guid Id, string FullName, string Email, string Role, string? Department);

    // Adımın onaylayıcısını bulur. Departman yöneticisi yoksa firmadaki bir yöneticiye, o da yoksa Admin'e düşer
    // (talep askıda kalmasın). Talep sahibi kendi talebini onaylayamaz.
    public static (Guid? UserId, string? Role) Resolve(ApprovalStepDef step, UserLite reporter, IReadOnlyList<UserLite> users)
    {
        var others = users.Where(u => u.Id != reporter.Id).ToList();
        UserLite? Fallback() =>
            others.Where(u => u.Role == Roles.Manager).OrderBy(u => u.FullName).FirstOrDefault()
            ?? others.Where(u => u.Role == Roles.Admin).OrderBy(u => u.FullName).FirstOrDefault();

        switch (step.Kind)
        {
            case "user":
                return (others.FirstOrDefault(u => u.Id == step.UserId)?.Id ?? Fallback()?.Id, null);
            case "role":
                return (null, step.Role);
            default:   // department_manager
                var dep = reporter.Department?.Trim();
                var m = string.IsNullOrEmpty(dep) ? null : others
                    .Where(u => u.Role is Roles.Manager or Roles.Admin && string.Equals(u.Department?.Trim(), dep, StringComparison.CurrentCultureIgnoreCase))
                    .OrderBy(u => u.Role == Roles.Manager ? 0 : 1).ThenBy(u => u.FullName).FirstOrDefault();
                return ((m ?? Fallback())?.Id, null);
        }
    }

    public static bool CanDecide(TicketApproval a, Guid userId, string role, Guid reporterId) =>
        a.Status == ApprovalState.Pending && userId != reporterId &&
        (a.ApproverId == userId || (a.ApproverRole is not null && a.ApproverRole == role) || role == Roles.Admin);

    // Yeni talep için onay adımlarını oluşturur ve ilk adımı başlatır
    public static async Task<List<Mail>> StartAsync(AppDbContext db, IConfiguration cfg, Ticket t, RequestType type,
        IReadOnlyList<ApprovalStepDef> steps, string summary)
    {
        var users = await TenantUsersAsync(db, t.TenantId);
        var reporter = users.First(u => u.Id == t.ReporterId);
        var rows = new List<TicketApproval>();
        var i = 0;
        foreach (var s in steps)
        {
            var (uid, role) = Resolve(s, reporter, users);
            rows.Add(new TicketApproval
            {
                TenantId = t.TenantId, TicketId = t.Id, Step = ++i, Label = RequestForms.StepLabel(s), ApproverId = uid, ApproverRole = role,
                // Onaylayacak kimse bulunamadıysa adım atlanır (not düşülür) — talep sonsuza dek askıda kalmasın
                Status = uid is null && role is null ? ApprovalState.Skipped : ApprovalState.Waiting,
                Note = uid is null && role is null ? "Onaylayacak kişi bulunamadı; adım atlandı." : null,
            });
        }
        db.TicketApprovals.AddRange(rows);
        t.ApprovalStatus = "pending";
        t.Status = TicketStatus.PendingApproval;
        Sla.EnterWaiting(t, DateTime.UtcNow);
        return await AdvanceAsync(db, cfg, t, rows, users, type.Name, summary, Guid.Empty);
    }

    // Karar: onay → sıradaki adım ya da kuyruk; red → talep kapanır
    public static async Task<List<Mail>> DecideAsync(AppDbContext db, IConfiguration cfg, Ticket t, TicketApproval a,
        Guid deciderId, bool approve, string? note)
    {
        var all = await db.TicketApprovals.IgnoreQueryFilters().Where(x => x.TicketId == t.Id).OrderBy(x => x.Step).ToListAsync();
        var users = await TenantUsersAsync(db, t.TenantId);
        var deciderName = users.FirstOrDefault(u => u.Id == deciderId)?.FullName ?? "Onaylayıcı";
        var now = DateTime.UtcNow;
        a.Status = approve ? ApprovalState.Approved : ApprovalState.Rejected;
        a.DecidedById = deciderId;
        a.DecidedAt = now;
        a.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        a.TokenHash = null;   // e-posta bağlantısı da artık geçersiz

        db.TicketMessages.Add(new TicketMessage
        {
            TenantId = t.TenantId, TicketId = t.Id, AuthorId = TicketIntake.System,
            Body = approve ? $"✓ {a.Label}: {deciderName} onayladı.{(a.Note is null ? "" : $" Not: {a.Note}")}"
                           : $"✗ {a.Label}: {deciderName} reddetti. Gerekçe: {a.Note}",
        });

        if (!approve)
        {
            foreach (var w in all.Where(x => x.Status is ApprovalState.Waiting or ApprovalState.Pending && x.Id != a.Id))
            { w.Status = ApprovalState.Skipped; w.TokenHash = null; }
            t.ApprovalStatus = "rejected";
            t.Status = TicketStatus.Closed;
            t.ResolvedAt = now;
            t.WaitingSince = null;
            t.ResolutionNote = $"Onay reddedildi ({a.Label}): {a.Note}";
            Events.Notify(db, t.TenantId, t.ReporterId, deciderId, "Talebiniz onaylanmadı", $"{t.Title} — {a.Note}", $"/tickets?open={t.Id}");
            return new();
        }
        var type = t.RequestTypeId is Guid rt ? await db.RequestTypes.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == rt) : null;
        return await AdvanceAsync(db, cfg, t, all, users, type?.Name ?? "Talep", Summary(t), deciderId);
    }

    private static string Summary(Ticket t)
    {
        var i = t.Description.IndexOf("— Form —", StringComparison.Ordinal);
        return i < 0 ? "" : t.Description[i..];
    }

    // Bekleyen ilk adımı başlatır; adım kalmadıysa talebi destek kuyruğuna alır
    private static async Task<List<Mail>> AdvanceAsync(AppDbContext db, IConfiguration cfg, Ticket t, List<TicketApproval> rows,
        IReadOnlyList<UserLite> users, string typeName, string summary, Guid actorId)
    {
        var mails = new List<Mail>();
        var next = rows.Where(x => x.Status == ApprovalState.Waiting).OrderBy(x => x.Step).FirstOrDefault();
        var reporter = users.FirstOrDefault(u => u.Id == t.ReporterId);
        if (next is null)
        {
            t.ApprovalStatus = "approved";
            t.Status = t.AssigneeId is null ? TicketStatus.Open : TicketStatus.Assigned;
            var (_, settings) = await Sla.LoadAsync(db, t.TenantId, ignoreFilters: true);
            Sla.LeaveWaiting(t, DateTime.UtcNow, settings);   // onayda geçen süre SLA'dan sayılmaz
            if (rows.Count > 0)
                Events.Notify(db, t.TenantId, t.ReporterId, actorId, "Talebiniz onaylandı", $"{t.Title} destek ekibine iletildi.", $"/tickets?open={t.Id}");
            foreach (var s in users.Where(u => u.Role is Roles.Agent or Roles.Manager or Roles.Admin && u.Id != actorId))
                Events.Notify(db, t.TenantId, s.Id, actorId, $"Onaylı yeni talep: {typeName}", t.Title, $"/tickets?open={t.Id}");
            return mails;
        }

        next.Status = ApprovalState.Pending;
        var raw = SessionCookies.NewSecret();
        next.TokenHash = SessionCookies.Hash(raw);
        next.TokenExpiresAt = DateTime.UtcNow.Add(LinkLife);
        var url = AuthTokens.FrontendUrl(cfg, $"/approvals/decide?token={raw}");

        var approvers = next.ApproverId is Guid id
            ? users.Where(u => u.Id == id).ToList()
            : users.Where(u => u.Role == next.ApproverRole && u.Id != t.ReporterId).ToList();
        foreach (var ap in approvers)
        {
            // Onaylayan talebi açıp görebilsin diye takipçi olur
            if (!t.Watchers.Contains(ap.Id)) t.Watchers = t.Watchers.Append(ap.Id).ToArray();
            Events.Notify(db, t.TenantId, ap.Id, actorId, $"Onayınız bekleniyor: {typeName}", t.Title, "/approvals");
            // Rol adımında herkese aynı bağlantı gider; ilk karar veren adımı kapatır
            mails.Add(new Mail(ap.Email, $"Onayınız bekleniyor: {t.Title}",
                ApprovalEmails.Request(ap.FullName, reporter?.FullName ?? "Bir çalışan", typeName, t.Title, summary, url)));
        }
        return mails;
    }

    private static async Task<List<UserLite>> TenantUsersAsync(AppDbContext db, Guid tenantId) =>
        await db.Users.IgnoreQueryFilters().Where(u => u.TenantId == tenantId && u.IsActive)
            .Select(u => new UserLite(u.Id, u.FullName, u.Email, u.Role, u.Department)).ToListAsync();
}
