using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Saklama politikası (KVKK m.4: kişisel veri işlendiği amaç için gerekli süre kadar saklanır).
// 6 saatte bir: süresi dolan denetim kayıtları silinir; firma açtıysa kapanmış taleplerin metni, yazışması ve ekleri
// silinir (talebin kendisi sayı/rapor için kalır: kategori, öncelik, süreler, SLA, puan).
public class RetentionService : BackgroundService
{
    public static DateTime? LastRunAt { get; private set; }
    public const string RedactedTitle = "[Saklama süresi doldu]";
    private readonly IServiceProvider _sp;
    private readonly IConfiguration _cfg;
    private readonly ILogger<RetentionService> _log;

    public RetentionService(IServiceProvider sp, IConfiguration cfg, ILogger<RetentionService> log) { _sp = sp; _cfg = cfg; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        await Task.Delay(TimeSpan.FromMinutes(2), stop);   // açılışı yavaşlatmasın
        while (!stop.IsCancellationRequested)
        {
            try { await RunOnceAsync(stop); }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.LogWarning(ex, "Saklama politikası çalışamadı"); }
            await Task.Delay(TimeSpan.FromHours(6), stop);
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var gotLock = await db.Database.SqlQueryRaw<bool>("SELECT pg_try_advisory_xact_lock(7342003) AS \"Value\"").FirstAsync(ct);
        if (!gotLock) return;
        LastRunAt = DateTime.UtcNow;
        var dir = _cfg["Uploads:Path"] ?? _cfg["Storage:Uploads"] ?? Path.Combine(AppContext.BaseDirectory, "uploads");
        foreach (var s in await db.TenantSettings.IgnoreQueryFilters().ToListAsync(ct))
        {
            var auditCut = DateTime.UtcNow.AddDays(-Math.Max(s.AuditRetentionDays, 90));
            // Silinecek en son kayıt zincirin yeni başlangıç noktası olur (doğrulama "eksik kayıt" demesin)
            var lastOld = await db.AuditLogs.IgnoreQueryFilters().Where(a => a.TenantId == s.TenantId && a.At < auditCut && a.Hash != null)
                .OrderByDescending(a => a.Seq).Select(a => new { a.Seq, a.Hash }).FirstOrDefaultAsync(ct);
            if (lastOld is not null)
            {
                await db.AuditLogs.IgnoreQueryFilters().Where(a => a.TenantId == s.TenantId && a.Seq <= lastOld.Seq).ExecuteDeleteAsync(ct);
                s.AuditPrunedThroughSeq = lastOld.Seq;
                s.AuditPrunedHash = lastOld.Hash;
                await db.SaveChangesAsync(ct);
            }
            var removed = await db.AuditLogs.IgnoreQueryFilters().Where(a => a.TenantId == s.TenantId && a.At < auditCut).ExecuteDeleteAsync(ct);
            if (s.TicketRetentionDays is not int days) { if (removed > 0) _log.LogInformation("Saklama: {N} eski denetim kaydı silindi", removed); continue; }

            var cut = DateTime.UtcNow.AddDays(-Math.Max(days, 90));
            var tickets = await db.Tickets.IgnoreQueryFilters()
                .Where(t => t.TenantId == s.TenantId && t.RedactedAt == null && (t.Status == TicketStatus.Resolved || t.Status == TicketStatus.Closed) && t.ResolvedAt < cut)
                .OrderBy(t => t.ResolvedAt).Take(500).ToListAsync(ct);
            if (tickets.Count == 0) continue;
            var ids = tickets.Select(t => t.Id).ToList();
            foreach (var t in tickets) Redact(t);
            await db.TicketMessages.IgnoreQueryFilters().Where(m => ids.Contains(m.TicketId))
                .ExecuteUpdateAsync(u => u.SetProperty(m => m.Body, "[silindi]"), ct);
            var atts = await db.Attachments.IgnoreQueryFilters().Where(a => a.TicketId != null && ids.Contains(a.TicketId.Value) && a.WorkItemId == null).ToListAsync(ct);
            foreach (var a in atts)
            {
                try { File.Delete(Path.Combine(dir, a.StoredName)); } catch (IOException) { }
                db.Attachments.Remove(a);
            }
            await db.AssistantQueries.IgnoreQueryFilters().Where(q => q.TenantId == s.TenantId && q.CreatedAt < cut).ExecuteDeleteAsync(ct);
            db.AuditLogs.Add(new AuditLog
            {
                TenantId = s.TenantId, UserName = "Sistem", Method = "KVKK", Path = "saklama", StatusCode = 200,
                Action = $"Saklama süresi dolan {tickets.Count} talebin içeriği ve {atts.Count} eki silindi ({days} gün)",
            });
            await db.SaveChangesAsync(ct);
            _log.LogInformation("Saklama: {N} talep anonimleştirildi", tickets.Count);
        }
        await tx.CommitAsync(ct);
    }

    // Saf (test edilebilir): kişisel bilgi taşıyabilecek her metin alanı temizlenir, sayısal alanlar kalır
    public static void Redact(Ticket t)
    {
        t.Title = $"{RedactedTitle} {t.Category}";
        t.Description = "";
        t.FormData = null;
        t.ResolutionNote = null;
        t.CsatComment = null;
        t.Watchers = Array.Empty<Guid>();
        t.RedactedAt = DateTime.UtcNow;
    }
}

// /health/ready: veritabanına gerçekten ulaşılabiliyor mu (yük dengeleyici / Docker sağlık kontrolü için).
// /health ise sadece uygulama ayakta mı (bağımlılık yok).
public class DatabaseReadyCheck : IHealthCheck
{
    private readonly AppDbContext _db;
    public DatabaseReadyCheck(AppDbContext db) => _db = db;
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try { return await _db.Database.CanConnectAsync(ct) ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Veritabanına bağlanılamıyor"); }
        catch (Exception e) { return HealthCheckResult.Unhealthy("Veritabanı hatası", e); }
    }
}
