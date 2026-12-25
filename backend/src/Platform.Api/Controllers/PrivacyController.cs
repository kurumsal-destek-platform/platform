using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api.Controllers;

// KVKK (6698) md. 11 hakları: veriye erişim (dışa aktarma) ve silme (anonimleştirme).
[Route("api/privacy")]
public class PrivacyController : ApiControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public PrivacyController(AppDbContext db) : base(db) { }

    private FileContentResult JsonFile(object data, string name) =>
        File(JsonSerializer.SerializeToUtf8Bytes(data, Json), "application/json", $"{name}-{DateTime.UtcNow:yyyyMMdd}.json");

    // Çalışan: kendisi hakkında tutulan tüm veriler
    [HttpGet("me/export")]
    public async Task<IActionResult> ExportMine()
    {
        var u = await Db.Users.FirstAsync(x => x.Id == Me);
        var tickets = await Db.Tickets.Where(t => t.ReporterId == Me).OrderBy(t => t.CreatedAt).ToListAsync();
        var messages = await Db.TicketMessages.Where(m => m.AuthorId == Me && !m.Internal).OrderBy(m => m.CreatedAt).ToListAsync();
        var questions = await Db.AssistantQueries.Where(q => q.UserId == Me).OrderBy(q => q.CreatedAt).ToListAsync();
        return JsonFile(new
        {
            exportedAt = DateTime.UtcNow,
            profile = new { u.FullName, u.Email, u.Role, u.CreatedAt, u.LastLoginAt },
            tickets = tickets.Select(t => new { t.Title, t.Description, t.Category, t.Priority, t.Status, t.CreatedAt, t.ResolvedAt, t.CsatRating, t.CsatComment }),
            messages = messages.Select(m => new { m.TicketId, m.Body, m.CreatedAt }),
            assistantQuestions = questions.Select(q => new { q.Question, q.Answer, q.CreatedAt }),
        }, "verilerim");
    }

    // Admin: firmanın tüm verisi (taşınabilirlik / sözleşme sonu). Şifre özetleri ve token'lar dahil edilmez.
    [HttpGet("tenant/export")]
    public async Task<IActionResult> ExportTenant()
    {
        if (MyRole != Roles.Admin) return Forbidden("Firma verisini sadece Admin dışa aktarabilir.");
        var tenant = await Db.Tenants.FirstAsync(t => t.Id == Db.CurrentTenantId);
        var users = await Db.Users.ToListAsync();
        return JsonFile(new
        {
            exportedAt = DateTime.UtcNow,
            company = new { tenant.Name },
            users = users.Select(u => new { u.Id, u.FullName, u.Email, u.Role, u.IsActive, u.CreatedAt, u.LastLoginAt }),
            tickets = await Db.Tickets.ToListAsync(),
            ticketMessages = await Db.TicketMessages.ToListAsync(),
            incidents = await Db.Incidents.ToListAsync(),
            articles = await Db.Articles.ToListAsync(),
            documents = await Db.KbDocuments.ToListAsync(),
            projects = await Db.Projects.ToListAsync(),
            sprints = await Db.Sprints.ToListAsync(),
            workItems = await Db.WorkItems.ToListAsync(),
            comments = await Db.Comments.ToListAsync(),
            slaPolicies = await Db.SlaPolicies.ToListAsync(),
            settings = await Db.TenantSettings.ToListAsync(),
            auditLog = await Db.AuditLogs.OrderByDescending(a => a.At).Take(5000).ToListAsync(),
        }, "firma-verisi");
    }

    public record RetentionRequest(int AuditRetentionDays, int? TicketRetentionDays);

    // Saklama politikası (Admin): denetim kaydı kaç gün tutulur, kapanmış talep içerikleri kaç gün sonra silinir
    [HttpGet("retention")]
    public async Task<IActionResult> GetRetention()
    {
        if (MyRole != Roles.Admin) return Forbidden("Saklama politikasını sadece Admin görebilir.");
        var s = await Db.TenantSettings.FirstOrDefaultAsync();
        return Ok(new { auditRetentionDays = s?.AuditRetentionDays ?? 730, ticketRetentionDays = s?.TicketRetentionDays, lastRunAt = RetentionService.LastRunAt });
    }

    [HttpPut("retention")]
    public async Task<IActionResult> SetRetention(RetentionRequest req)
    {
        if (MyRole != Roles.Admin) return Forbidden("Saklama politikasını sadece Admin değiştirebilir.");
        if (req.AuditRetentionDays is < 90 or > 3650) return BadRequest(new { message = "Denetim kaydı 90 gün ile 10 yıl arasında tutulabilir." });
        if (req.TicketRetentionDays is int d && d is < 90 or > 3650) return BadRequest(new { message = "Talep saklama süresi 90 gün ile 10 yıl arasında olmalı (ya da boş: süresiz)." });
        var s = await Db.TenantSettings.FirstOrDefaultAsync();
        if (s is null) { s = new TenantSettings { TenantId = Db.CurrentTenantId!.Value }; Db.TenantSettings.Add(s); }
        s.AuditRetentionDays = req.AuditRetentionDays;
        s.TicketRetentionDays = req.TicketRetentionDays;
        await Db.SaveChangesAsync();
        return Ok(new { s.AuditRetentionDays, s.TicketRetentionDays });
    }

    // KVKK kalkanı raporu (Yönetici/Admin): son N günde ne tür hassas veri yakalanıp maskelendi.
    // Kaynak denetim kaydıdır; değerlerin kendisi hiçbir yerde tutulmaz.
    [HttpGet("shield/report")]
    public async Task<IActionResult> ShieldReport(int days = 30)
    {
        if (!IsManagerOrAdmin) return Forbidden("Bu raporu sadece yönetici görebilir.");
        days = Math.Clamp(days, 1, 365);
        var since = DateTime.UtcNow.AddDays(-days);
        var rows = await Db.AuditLogs.Where(a => a.Method == "KVKK" && a.At >= since)
            .OrderByDescending(a => a.At).Select(a => new { a.Action, a.UserName, a.Path, a.At }).ToListAsync();
        var byType = PiiShield.Labels.ToDictionary(kv => kv.Key, _ => 0);
        foreach (var r in rows)
            foreach (var kv in PiiShield.Labels)
            {
                var m = System.Text.RegularExpressions.Regex.Match(r.Action, System.Text.RegularExpressions.Regex.Escape(kv.Value) + @" ×(\d+)");
                if (m.Success) byType[kv.Key] += int.Parse(m.Groups[1].Value);
            }
        return Ok(new
        {
            days, events = rows.Count, total = byType.Values.Sum(),
            byType = byType.Where(kv => kv.Key != PiiShield.Phone).Select(kv => new { type = kv.Key, label = PiiShield.Labels[kv.Key], count = kv.Value }),
            recent = rows.Take(20).Select(r => new { action = r.Action[PiiShield.ActionPrefix.Length..], r.UserName, source = SourceLabel(r.Path), r.At }),
        });
    }

    private static string SourceLabel(string path) =>
        path == "e-posta" ? "E-posta" : path.Contains("/messages") ? "Talep mesajı" : path.StartsWith("/api/tickets") ? "Talep"
        : path.StartsWith("/api/kb") ? "Bilgi bankası / asistan" : path.Contains("/comments") ? "İş yorumu" : path.StartsWith("/api/workitems") || path.StartsWith("/api/projects") ? "İş kaydı"
        : path == "geçmiş tarama" ? "Geçmiş kayıt taraması" : "Diğer";

    // Admin: kalkan açılmadan ÖNCE kaydedilmiş verileri tarar. dryRun=true sadece sayar, false maskeler (geri alınamaz).
    [HttpPost("shield/scan")]
    public async Task<IActionResult> ScanExisting(bool dryRun = true)
    {
        if (MyRole != Roles.Admin) return Forbidden("Geçmiş kayıtları sadece Admin tarayabilir.");
        var s = new PiiShield.Session();
        int records = 0;
        void Fix<T>(List<T> list, params (Func<T, string?> get, Action<T, string> set)[] fields)
        {
            foreach (var x in list)
            {
                var hit = false;
                foreach (var (get, set) in fields)
                {
                    var before = get(x);
                    var after = s.Clean(before);
                    if (before is not null && after != before) { hit = true; if (!dryRun) set(x, after); }
                }
                if (hit) records++;
            }
        }
        Fix(await Db.Tickets.ToListAsync(), (t => t.Title, (t, v) => t.Title = v), (t => t.Description, (t, v) => t.Description = v), (t => t.ResolutionNote, (t, v) => t.ResolutionNote = v));
        Fix(await Db.TicketMessages.ToListAsync(), (m => m.Body, (m, v) => m.Body = v));
        Fix(await Db.WorkItems.ToListAsync(), (w => w.Title, (w, v) => w.Title = v), (w => w.Description, (w, v) => w.Description = v));
        Fix(await Db.Comments.ToListAsync(), (c => c.Body, (c, v) => c.Body = v));
        Fix(await Db.Articles.ToListAsync(), (a => a.Title, (a, v) => a.Title = v), (a => a.Body, (a, v) => a.Body = v));
        Fix(await Db.ArticleRevisions.ToListAsync(), (a => a.Title, (a, v) => a.Title = v), (a => a.Body, (a, v) => a.Body = v));
        Fix(await Db.AssistantQueries.ToListAsync(), (q => q.Question, (q, v) => q.Question = v), (q => q.Answer, (q, v) => q.Answer = v));
        if (!dryRun && s.Total > 0)
        {
            var name = await Db.Users.Where(u => u.Id == Me).Select(u => u.FullName).FirstAsync();
            Db.AuditLogs.Add(new AuditLog
            {
                TenantId = Db.CurrentTenantId!.Value, UserId = Me, UserName = name, Method = "KVKK", Path = "geçmiş tarama", StatusCode = 200,
                Action = $"{PiiShield.ActionPrefix}{s.Summary} maskelendi",
            });
            await Db.SaveChangesAsync();
        }
        return Ok(new
        {
            dryRun, records, total = s.Total,
            byType = s.Counts.Select(kv => new { type = kv.Key, label = PiiShield.Labels[kv.Key], count = kv.Value }),
        });
    }

    // Admin: ayrılan çalışanın kişisel verisini anonimleştir. Ticket'lar ve istatistikler korunur, kişi tanınamaz hale gelir.
    [HttpPost("users/{id:guid}/anonymize")]
    public async Task<IActionResult> Anonymize(Guid id)
    {
        if (MyRole != Roles.Admin) return Forbidden("Kişisel veri silme işlemini sadece Admin yapabilir.");
        if (id == Me) return BadRequest(new { message = "Kendi hesabınızı anonimleştiremezsiniz." });
        var u = await Db.Users.FirstOrDefaultAsync(x => x.Id == id);
        if (u is null) return NotFound();

        var label = $"Silinmiş kullanıcı #{id.ToString("N")[..6]}";
        u.FullName = label;
        u.Email = $"silindi-{id:N}@anonim.local";
        u.PasswordHash = "";
        u.IsActive = false;
        u.EmailConfirmed = false;
        u.LastLoginAt = null;
        u.SecurityStamp = Guid.NewGuid().ToString("N");   // açık oturumlar hemen kapanır

        Db.AuthTokens.RemoveRange(await Db.AuthTokens.Where(t => t.UserId == id).ToListAsync());
        Db.Notifications.RemoveRange(await Db.Notifications.Where(n => n.UserId == id).ToListAsync());
        Db.SavedFilters.RemoveRange(await Db.SavedFilters.Where(f => f.OwnerId == id && !f.Shared).ToListAsync());
        foreach (var q in await Db.AssistantQueries.Where(q => q.UserId == id).ToListAsync()) { q.UserId = Guid.Empty; q.ConversationId = null; q.Answer = null; }
        foreach (var a in await Db.AuditLogs.Where(a => a.UserId == id).ToListAsync()) { a.UserName = label; a.Ip = null; }
        foreach (var t in await Db.Tickets.Where(t => t.ReporterId == id && t.CsatComment != null).ToListAsync()) t.CsatComment = null;

        await Db.SaveChangesAsync();
        return Ok(new { message = $"Kişisel veriler silindi. Kullanıcı artık \"{label}\" olarak görünecek." });
    }
}
