using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;

namespace Platform.Infrastructure;

// Değiştirilemez denetim kaydı: her kayıt bir öncekinin özetini taşır (hash zinciri).
// Özet HMAC-SHA256 ile hesaplanır; anahtar veritabanında DEĞİL, sunucu yapılandırmasındadır (JWT anahtarından türetilir
// ya da Audit:ChainKey). Veritabanına erişen biri bir satırı değiştirir, siler ya da araya satır eklerse özetleri
// yeniden hesaplayamaz ve doğrulama ilk bozuk kaydı gösterir.
//
// Özete girmeyen alanlar: UserName ve Ip. KVKK silme hakkı (md. 11) bunları anonimleştirebilmeli; kimin yaptığı
// UserId ile özete girer. Böylece "değiştirilemezlik" ile "unutulma hakkı" çatışmaz.
public static class AuditChain
{
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";
    private static byte[] _key = SHA256.HashData(Encoding.UTF8.GetBytes("esenn-audit-chain|gelistirme"));

    // Program.cs açılışta çağırır
    public static void Configure(string secret) =>
        _key = SHA256.HashData(Encoding.UTF8.GetBytes("esenn-audit-chain|" + secret));

    // Postgres zamanı mikro saniye hassasiyetinde saklar; özet, okunan değerle aynı olsun diye yazmadan önce kırpılır
    public static DateTime Normalize(DateTime t) =>
        new(t.Ticks - t.Ticks % 10, DateTimeKind.Utc);

    public static string Canonical(AuditLog a, string prev) => string.Join('\u001f',
        a.Seq.ToString(CultureInfo.InvariantCulture), a.TenantId.ToString("N"), a.UserId?.ToString("N") ?? "-",
        Normalize(a.At).Ticks.ToString(CultureInfo.InvariantCulture), a.Method, a.Path,
        a.StatusCode.ToString(CultureInfo.InvariantCulture), a.Action, prev);

    public static string Compute(AuditLog a, string prev) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(Canonical(a, prev)))).ToLowerInvariant();

    // Yeni kayda sıra no ve özet verir
    public static void Seal(AuditLog a, long prevSeq, string prevHash)
    {
        a.At = Normalize(a.At);
        a.Seq = prevSeq + 1;
        a.PrevHash = prevHash;
        a.Hash = Compute(a, prevHash);
    }

    public record Problem(long Seq, Guid? Id, DateTime? At, string Kind, string Detail);
    public record Report(bool Ok, long Checked, long FirstSeq, long LastSeq, string HeadHash, long PrunedThrough, IReadOnlyList<Problem> Problems);

    // Saf doğrulama (test edilebilir): kayıtlar Seq sırasıyla gelir
    public sealed class Verifier
    {
        private long _expect;
        private string _prev;
        private readonly List<Problem> _problems = new();
        private long _checked, _first = -1, _last;
        private readonly long _pruned;

        public Verifier(long prunedThrough, string? prunedHash)
        {
            _pruned = prunedThrough;
            _expect = prunedThrough + 1;
            _prev = string.IsNullOrEmpty(prunedHash) ? Genesis : prunedHash;
        }

        public void Add(AuditLog a)
        {
            _checked++;
            if (_first < 0) _first = a.Seq;
            _last = a.Seq;
            if (a.Seq != _expect)
            {
                Flag(a, a.Seq > _expect ? "eksik" : "sıra dışı",
                    a.Seq > _expect ? $"#{_expect}–#{a.Seq - 1} arası kayıt silinmiş" : $"#{a.Seq} beklenmeyen yerde (#{_expect} bekleniyordu)");
                _expect = a.Seq;
            }
            if (a.PrevHash != _prev)
                Flag(a, "bağ koptu", "önceki kaydın özeti eşleşmiyor (araya kayıt eklenmiş ya da önceki kayıt silinmiş)");
            if (a.Hash != Compute(a, a.PrevHash ?? ""))
                Flag(a, "değiştirilmiş", "kaydın içeriği yazıldıktan sonra değiştirilmiş");
            _prev = a.Hash ?? "";
            _expect++;
        }

        private void Flag(AuditLog a, string kind, string detail)
        {
            if (_problems.Count < 50) _problems.Add(new Problem(a.Seq, a.Id, a.At, kind, detail));
        }

        public Report Result() => new(_problems.Count == 0, _checked, Math.Max(_first, 0), _last,
            _prev, _pruned, _problems);
    }

    // Veritabanından sayfa sayfa okuyarak doğrular (büyük kayıtlarda belleği şişirmez)
    public static async Task<Report> VerifyAsync(AppDbContext db, Guid tenantId, CancellationToken ct = default)
    {
        var s = await db.TenantSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.TenantId == tenantId, ct);
        var v = new Verifier(s?.AuditPrunedThroughSeq ?? 0, s?.AuditPrunedHash);
        long after = long.MinValue;
        while (true)
        {
            var page = await db.AuditLogs.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.TenantId == tenantId && a.Seq > after).OrderBy(a => a.Seq).Take(2000).ToListAsync(ct);
            foreach (var a in page) v.Add(a);
            if (page.Count < 2000) break;
            after = page[^1].Seq;
        }
        return v.Result();
    }

    // SaveChanges öncesi: eklenen denetim kayıtlarını firmaya göre sıraya koyup mühürler.
    // Aynı firmaya aynı anda yazan istekler sırayı bozmasın diye işlem içinde firma kilidi alınır.
    internal static async Task SealPendingAsync(AppDbContext db, CancellationToken ct)
    {
        var added = db.ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToList();
        if (added.Count == 0) return;
        foreach (var group in added.GroupBy(a => a.TenantId))
        {
            if (db.Database.IsRelational())
                await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", new object[] { LockKey(group.Key) }, ct);
            var (seq, hash) = await TailAsync(db, group.Key, ct);
            foreach (var a in group.OrderBy(x => x.At))
            {
                Seal(a, seq, hash);
                (seq, hash) = (a.Seq, a.Hash!);
            }
        }
    }

    private static async Task<(long, string)> TailAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var last = await db.AuditLogs.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Hash != null).OrderByDescending(a => a.Seq)
            .Select(a => new { a.Seq, a.Hash }).FirstOrDefaultAsync(ct);
        if (last is not null) return (last.Seq, last.Hash!);
        var s = await db.TenantSettings.IgnoreQueryFilters().AsNoTracking().Where(x => x.TenantId == tenantId)
            .Select(x => new { x.AuditPrunedThroughSeq, x.AuditPrunedHash }).FirstOrDefaultAsync(ct);
        return s is null ? (0, Genesis) : (s.AuditPrunedThroughSeq, s.AuditPrunedHash ?? Genesis);
    }

    public static long LockKey(Guid tenantId) => 0x4155_4449_0000_0000L ^ BitConverter.ToInt64(tenantId.ToByteArray(), 0);

    // Zincirden önceki eski kayıtlar (Hash boş): açılışta bir kez, zaman sırasıyla zincire bağlanır
    public static async Task<int> BackfillAsync(AppDbContext db, CancellationToken ct = default)
    {
        var tenants = await db.AuditLogs.IgnoreQueryFilters().Where(a => a.Hash == null).Select(a => a.TenantId).Distinct().ToListAsync(ct);
        var n = 0;
        foreach (var t in tenants)
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", new object[] { LockKey(t) }, ct);
            var (seq, hash) = await TailAsync(db, t, ct);
            var rows = await db.AuditLogs.IgnoreQueryFilters().Where(a => a.TenantId == t && a.Hash == null)
                .OrderBy(a => a.At).ThenBy(a => a.Id).ToListAsync(ct);
            foreach (var a in rows) { Seal(a, seq, hash); (seq, hash) = (a.Seq, a.Hash!); n++; }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            db.ChangeTracker.Clear();
        }
        return n;
    }
}
