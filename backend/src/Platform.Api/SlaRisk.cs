using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// SLA ihlali tahmini: talep açıldığı anda "çözüm süresini aşma olasılığı" (docs/SLA-TAHMINI.md).
// Model: lojistik regresyon (paketsiz, firmanın kendi geçmişinden eğitilir). Seçim gerekçesi: az veriyle kararlı,
// her özelliğin etkisi okunabilir (odds oranı), birkaç milisaniyede tahmin; destek ekibi "neden riskli?" sorusunun
// cevabını görebilir. Yalnızca talep AÇILDIĞI ANDA bilinen bilgiler kullanılır (gelecekten sızıntı yok).
public static class SlaRisk
{
    public const int MinSamples = 300;
    public const int MinEachClass = 30;

    // Eğitim/tahmin için bir talebin açılış anındaki özeti
    public sealed record Row(DateTime CreatedAt, string Priority, string Category, string? Department, int DescriptionLength,
        int OpenQueue, bool Breached);

    public sealed class Model
    {
        public string[] Features { get; set; } = Array.Empty<string>();
        public double[] Weights { get; set; } = Array.Empty<double>();
        public double Bias { get; set; }
        public double[] Mean { get; set; } = Array.Empty<double>();
        public double[] Std { get; set; } = Array.Empty<double>();
        public double Threshold { get; set; } = 0.5;
        public string[] Categories { get; set; } = Array.Empty<string>();
        public string[] Departments { get; set; } = Array.Empty<string>();

        public double Predict(Row r)
        {
            var x = Vector(r, Categories, Departments);
            var z = Bias;
            for (var i = 0; i < x.Length; i++) z += Weights[i] * ((x[i] - Mean[i]) / Std[i]);
            return Sigmoid(z);
        }

        // Bu talep için riski en çok artıran etkenler (destek ekibine "neden" açıklaması)
        public IReadOnlyList<string> Reasons(Row r, int top = 3)
        {
            var x = Vector(r, Categories, Departments);
            return Enumerable.Range(0, x.Length)
                .Select(i => (i, c: Weights[i] * ((x[i] - Mean[i]) / Std[i])))
                .Where(p => p.c > 0.15).OrderByDescending(p => p.c).Take(top)
                .Select(p => Label(Features[p.i])).ToList();
        }
    }

    public sealed record Metrics(int Train, int Test, double PositiveRate, double Auc, double Accuracy, double BaselineAccuracy,
        double Precision, double Recall, double F1, double Brier, double Threshold);

    public sealed record Importance(string Feature, string Label, double Weight, double OddsRatio);

    public sealed record Result(Model Model, Metrics Metrics, IReadOnlyList<Importance> Importances);

    public static readonly string[] Priorities = { "Low", "Medium", "High", "Critical" };

    // Türkiye saati (UTC+3, yaz saati yok)
    public static DateTime Local(DateTime utc) => utc.AddHours(3);
    public static bool AfterHours(DateTime utc) { var h = Local(utc).Hour; return h < 9 || h >= 18; }
    public static bool Weekend(DateTime utc) => Local(utc).DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public static string[] FeatureNames(string[] cats, string[] depts) =>
        Priorities.Select(p => "oncelik:" + p)
            .Concat(cats.Select(c => "kategori:" + c))
            .Concat(depts.Select(d => "departman:" + d))
            .Concat(new[] { "mesai_disi", "hafta_sonu", "aciklama_uzunlugu", "kuyruk" }).ToArray();

    public static double[] Vector(Row r, string[] cats, string[] depts)
    {
        var v = new double[Priorities.Length + cats.Length + depts.Length + 4];
        var i = Array.IndexOf(Priorities, r.Priority);
        if (i >= 0) v[i] = 1;
        var o = Priorities.Length;
        i = Array.IndexOf(cats, r.Category);
        if (i >= 0) v[o + i] = 1;
        o += cats.Length;
        i = r.Department is null ? -1 : Array.IndexOf(depts, r.Department);
        if (i >= 0) v[o + i] = 1;
        o += depts.Length;
        v[o] = AfterHours(r.CreatedAt) ? 1 : 0;
        v[o + 1] = Weekend(r.CreatedAt) ? 1 : 0;
        v[o + 2] = Math.Log(1 + Math.Max(0, r.DescriptionLength));
        v[o + 3] = Math.Log(1 + Math.Max(0, r.OpenQueue));
        return v;
    }

    public static string Label(string feature)
    {
        var parts = feature.Split(':', 2);
        return parts[0] switch
        {
            "oncelik" => "Öncelik: " + parts[1] switch { "Low" => "Düşük", "Medium" => "Orta", "High" => "Yüksek", "Critical" => "Kritik", var x => x },
            "kategori" => "Kategori: " + parts[1],
            "departman" => "Departman: " + parts[1],
            "mesai_disi" => "Mesai dışında açıldı",
            "hafta_sonu" => "Hafta sonu açıldı",
            "aciklama_uzunlugu" => "Uzun açıklama",
            "kuyruk" => "Destek kuyruğu yoğun",
            _ => feature,
        };
    }

    private static double Sigmoid(double z) => z >= 0 ? 1 / (1 + Math.Exp(-z)) : Math.Exp(z) / (1 + Math.Exp(z));

    // Eğitim: zamana göre sıralı veride ilk %80 eğitim, son %20 test (gelecek, geçmişle tahmin edilir).
    public static Result? Train(IReadOnlyList<Row> rows, int epochs = 400, double l2 = 1e-3)
    {
        var data = rows.OrderBy(r => r.CreatedAt).ToList();
        var pos = data.Count(r => r.Breached);
        if (data.Count < MinSamples || pos < MinEachClass || data.Count - pos < MinEachClass) return null;
        var cut = (int)(data.Count * 0.8);
        var train = data.Take(cut).ToList();
        var test = data.Skip(cut).ToList();

        // Sık görülen kategori ve departmanlar ayrı özellik; nadirler "diğer" (sıfır vektör)
        string[] Top(Func<Row, string?> key, int k, int min) => train.Select(key).Where(x => !string.IsNullOrEmpty(x))
            .GroupBy(x => x!).Where(g => g.Count() >= min).OrderByDescending(g => g.Count()).Take(k).Select(g => g.Key).ToArray();
        var cats = Top(r => r.Category, 10, 20);
        var depts = Top(r => r.Department, 8, 20);
        var names = FeatureNames(cats, depts);
        var d = names.Length;

        var X = train.Select(r => Vector(r, cats, depts)).ToArray();
        var y = train.Select(r => r.Breached ? 1.0 : 0.0).ToArray();
        var mean = new double[d];
        var std = new double[d];
        for (var j = 0; j < d; j++)
        {
            mean[j] = X.Average(x => x[j]);
            var v = X.Average(x => (x[j] - mean[j]) * (x[j] - mean[j]));
            std[j] = v < 1e-12 ? 1 : Math.Sqrt(v);
        }
        var Z = X.Select(x => x.Select((v, j) => (v - mean[j]) / std[j]).ToArray()).ToArray();

        // Sınıf ağırlığı: ihlaller azınlıksa model onları görmezden gelmesin
        var trainPos = y.Sum();
        var wPos = trainPos == 0 ? 1 : (y.Length - trainPos) / trainPos;
        var w = new double[d];
        var b = Math.Log((trainPos + 1) / (y.Length - trainPos + 1));
        // Adam ile tam yığın gradyan inişi
        double[] m = new double[d + 1], s = new double[d + 1];
        const double lr = 0.05, b1 = 0.9, b2 = 0.999, eps = 1e-8;
        var n = Z.Length;
        for (var epoch = 1; epoch <= epochs; epoch++)
        {
            var g = new double[d + 1];
            double totalW = 0;
            for (var i = 0; i < n; i++)
            {
                var z = b;
                var zi = Z[i];
                for (var j = 0; j < d; j++) z += w[j] * zi[j];
                var cw = y[i] > 0 ? wPos : 1;
                var err = (Sigmoid(z) - y[i]) * cw;
                totalW += cw;
                for (var j = 0; j < d; j++) g[j] += err * zi[j];
                g[d] += err;
            }
            for (var j = 0; j <= d; j++)
            {
                var gj = g[j] / totalW + (j < d ? l2 * w[j] : 0);
                m[j] = b1 * m[j] + (1 - b1) * gj;
                s[j] = b2 * s[j] + (1 - b2) * gj * gj;
                var step = lr * (m[j] / (1 - Math.Pow(b1, epoch))) / (Math.Sqrt(s[j] / (1 - Math.Pow(b2, epoch))) + eps);
                if (j < d) w[j] -= step; else b -= step;
            }
        }

        var model = new Model { Features = names, Weights = w, Bias = b, Mean = mean, Std = std, Categories = cats, Departments = depts };
        // Eşik: eğitim verisinde F1'i en yüksek yapan olasılık
        var trainP = train.Select(model.Predict).ToArray();
        model.Threshold = Enumerable.Range(5, 90).Select(t => t / 100.0)
            .OrderByDescending(t => F1(trainP, y, t)).First();

        var testP = test.Select(model.Predict).ToArray();
        var testY = test.Select(r => r.Breached ? 1.0 : 0.0).ToArray();
        var metrics = Evaluate(testP, testY, model.Threshold, train.Count);
        var imp = names.Select((f, j) => new Importance(f, Label(f), Math.Round(w[j], 3), Math.Round(Math.Exp(w[j]), 2)))
            .OrderByDescending(x => Math.Abs(x.Weight)).ToList();
        return new Result(model, metrics, imp);
    }

    private static double F1(double[] p, double[] y, double t)
    {
        double tp = 0, fp = 0, fn = 0;
        for (var i = 0; i < p.Length; i++)
        {
            var pred = p[i] >= t;
            if (pred && y[i] > 0) tp++; else if (pred) fp++; else if (y[i] > 0) fn++;
        }
        return tp == 0 ? 0 : 2 * tp / (2 * tp + fp + fn);
    }

    public static Metrics Evaluate(double[] p, double[] y, double threshold, int trainCount)
    {
        double tp = 0, fp = 0, tn = 0, fn = 0, brier = 0;
        for (var i = 0; i < p.Length; i++)
        {
            var pred = p[i] >= threshold;
            if (pred && y[i] > 0) tp++; else if (pred) fp++; else if (y[i] > 0) fn++; else tn++;
            brier += (p[i] - y[i]) * (p[i] - y[i]);
        }
        var n = Math.Max(1, p.Length);
        var posRate = y.Sum() / n;
        var precision = tp + fp == 0 ? 0 : tp / (tp + fp);
        var recall = tp + fn == 0 ? 0 : tp / (tp + fn);
        var f1 = precision + recall == 0 ? 0 : 2 * precision * recall / (precision + recall);
        return new Metrics(trainCount, p.Length, R(posRate), R(Auc(p, y)), R((tp + tn) / n), R(Math.Max(posRate, 1 - posRate)),
            R(precision), R(recall), R(f1), R(brier / n), R(threshold));
    }

    private static double R(double x) => Math.Round(x, 3);

    // ROC eğrisi altındaki alan (sıra istatistiği; eşitlikler ortalama sırayla)
    public static double Auc(double[] p, double[] y)
    {
        var idx = Enumerable.Range(0, p.Length).OrderBy(i => p[i]).ToArray();
        var ranks = new double[p.Length];
        for (var i = 0; i < idx.Length;)
        {
            var j = i;
            while (j + 1 < idx.Length && p[idx[j + 1]] == p[idx[i]]) j++;
            var r = (i + j) / 2.0 + 1;
            for (var k = i; k <= j; k++) ranks[idx[k]] = r;
            i = j + 1;
        }
        double nPos = y.Count(v => v > 0), nNeg = y.Length - nPos;
        if (nPos == 0 || nNeg == 0) return 0.5;
        var sumPos = ranks.Where((_, i) => y[i] > 0).Sum();
        return (sumPos - nPos * (nPos + 1) / 2) / (nPos * nNeg);
    }

    // ---- Veritabanından eğitim verisi: kapanmış (ya da süresi geçmiş) talepler, açılış anındaki kuyrukla
    public static async Task<List<Row>> LoadRowsAsync(AppDbContext db, Guid tenantId, int max = 50_000, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var tickets = await db.Tickets.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.TenantId == tenantId && t.MergedIntoId == null && t.ResolutionDueAt != null && (t.ResolvedAt != null || t.ResolutionDueAt < now))
            .OrderByDescending(t => t.CreatedAt).Take(max)
            .Select(t => new { t.CreatedAt, t.ResolvedAt, t.ResolutionDueAt, t.Priority, t.Category, t.ReporterId, Len = t.Description.Length })
            .ToListAsync(ct);
        if (tickets.Count == 0) return new();
        var from = tickets.Min(t => t.CreatedAt);
        // Kuyruk: o an açık olan talepler = o ana kadar açılan − o ana kadar çözülen
        var opens = await db.Tickets.IgnoreQueryFilters().AsNoTracking().Where(t => t.TenantId == tenantId && t.CreatedAt >= from.AddDays(-30))
            .Select(t => new { t.CreatedAt, t.ResolvedAt }).ToListAsync(ct);
        var created = opens.Select(o => o.CreatedAt).OrderBy(x => x).ToArray();
        var resolved = opens.Where(o => o.ResolvedAt != null).Select(o => o.ResolvedAt!.Value).OrderBy(x => x).ToArray();
        var depts = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.TenantId == tenantId)
            .ToDictionaryAsync(u => u.Id, u => u.Department, ct);
        return tickets.Select(t => new Row(t.CreatedAt, t.Priority, t.Category, depts.GetValueOrDefault(t.ReporterId), t.Len,
            Math.Max(0, Before(created, t.CreatedAt) - Before(resolved, t.CreatedAt)),
            (t.ResolvedAt ?? now) > t.ResolutionDueAt!.Value)).ToList();
    }

    private static int Before(DateTime[] sorted, DateTime t)
    {
        var i = Array.BinarySearch(sorted, t);
        if (i < 0) return ~i;
        while (i > 0 && sorted[i - 1] == t) i--;
        return i;
    }

    // ---- Kayıtlı model (firma başına en yeni)
    public static async Task<Model?> CurrentAsync(AppDbContext db, Guid tenantId) =>
        (await ShortCache.GetOrAddAsync($"slamodel:{tenantId}", TimeSpan.FromMinutes(5), async () =>
        {
            var m = await db.SlaModels.IgnoreQueryFilters().AsNoTracking().Where(x => x.TenantId == tenantId)
                .OrderByDescending(x => x.TrainedAt).Select(x => x.ModelJson).FirstOrDefaultAsync();
            return new Holder(m is null ? null : JsonSerializer.Deserialize<Model>(m));
        })).Model;

    private sealed record Holder(Model? Model);

    public static async Task<Row> RowForAsync(AppDbContext db, Ticket t)
    {
        var open = new[] { TicketStatus.Open, TicketStatus.Assigned, TicketStatus.InProgress, TicketStatus.Waiting, TicketStatus.PendingApproval };
        var queue = await db.Tickets.IgnoreQueryFilters().CountAsync(x => x.TenantId == t.TenantId && open.Contains(x.Status));
        var dept = await db.Users.IgnoreQueryFilters().Where(u => u.Id == t.ReporterId).Select(u => u.Department).FirstOrDefaultAsync();
        return new Row(t.CreatedAt, t.Priority, t.Category, dept, t.Description.Length, queue, false);
    }

    // Yeni talebe risk puanı (model yoksa boş kalır; hata talep açmayı asla engellemez)
    public static async Task ScoreAsync(AppDbContext db, Ticket t)
    {
        try
        {
            if (t.ResolutionDueAt is null || await CurrentAsync(db, t.TenantId) is not { } model) return;
            t.SlaRisk = Math.Round(model.Predict(await RowForAsync(db, t)), 3);
        }
        catch (Exception) { /* tahmin isteğe bağlı */ }
    }

    // Eğit + kaydet + açık talepleri yeniden puanla
    public static async Task<(SlaModel? saved, int samples, int positives)> TrainAndSaveAsync(AppDbContext db, Guid tenantId, string source,
        IReadOnlyList<Row>? rows = null, CancellationToken ct = default)
    {
        rows ??= await LoadRowsAsync(db, tenantId, ct: ct);
        var result = Train(rows);
        var positives = rows.Count(r => r.Breached);
        if (result is null) return (null, rows.Count, positives);
        var rec = new SlaModel
        {
            TenantId = tenantId, Source = source, SampleCount = rows.Count,
            ModelJson = JsonSerializer.Serialize(result.Model),
            MetricsJson = JsonSerializer.Serialize(new { result.Metrics, importances = result.Importances }),
        };
        db.SlaModels.Add(rec);
        // Eski modellerden son 5'i kalsın (karşılaştırma için)
        var old = await db.SlaModels.IgnoreQueryFilters().Where(x => x.TenantId == tenantId).OrderByDescending(x => x.TrainedAt).Skip(4).ToListAsync(ct);
        db.SlaModels.RemoveRange(old);
        await db.SaveChangesAsync(ct);
        ShortCache.Invalidate($"slamodel:{tenantId}");

        var openStates = new[] { TicketStatus.Open, TicketStatus.Assigned, TicketStatus.InProgress, TicketStatus.Waiting, TicketStatus.PendingApproval };
        var open = await db.Tickets.IgnoreQueryFilters().Where(x => x.TenantId == tenantId && openStates.Contains(x.Status) && x.ResolutionDueAt != null)
            .OrderByDescending(x => x.CreatedAt).Take(5000).ToListAsync(ct);
        var queue = open.Count;
        var depts = await db.Users.IgnoreQueryFilters().AsNoTracking().Where(u => u.TenantId == tenantId).ToDictionaryAsync(u => u.Id, u => u.Department, ct);
        foreach (var t in open)
            t.SlaRisk = Math.Round(result.Model.Predict(new Row(t.CreatedAt, t.Priority, t.Category, depts.GetValueOrDefault(t.ReporterId),
                t.Description.Length, queue, false)), 3);
        await db.SaveChangesAsync(ct);
        return (rec, rows.Count, positives);
    }
}

// Benzetim verisi: modelin doğru çalıştığını, gerçek firma verisi birikmeden önce sınamak için. Varsayımlar
// docs/SLA-TAHMINI.md'de açıkça yazılıdır; model bu varsayımları bilmez, sadece veriden öğrenir.
public static class SlaRiskSim
{
    public static readonly (string Name, double Effect, double Share)[] Categories =
    {
        ("Ağ/VPN", 0.25, 0.18), ("Donanım", 0.55, 0.14), ("Yazılım", 0.0, 0.2), ("E-posta", -0.45, 0.12),
        ("Erişim/Yetki", -0.2, 0.12), ("ERP", 0.7, 0.08), ("Yazıcı", 0.1, 0.08), ("Diğer", 0.0, 0.08),
    };

    public static readonly (string Name, double Effect)[] Departments =
        { ("Muhasebe", 0.15), ("Satış", 0.0), ("Operasyon", 0.1), ("İnsan Kaynakları", -0.1), ("IT Destek", -0.25), ("Lojistik", 0.05) };

    public static readonly Dictionary<string, double> PriorityEffect = new() { ["Low"] = -1.5, ["Medium"] = -1.0, ["High"] = -0.35, ["Critical"] = 0.35 };

    public static List<SlaRisk.Row> Generate(int n, int seed = 42) => GenerateWithTruth(n, seed).Select(x => x.Row).ToList();

    // Gerçek (benzetimdeki) ihlal olasılığıyla birlikte: modelin ulaşabileceği en iyi AUC'yi hesaplamak için
    public static List<(SlaRisk.Row Row, double TrueProbability)> GenerateWithTruth(int n, int seed = 42)
    {
        var rnd = new Random(seed);
        var start = new DateTime(2025, 1, 6, 0, 0, 0, DateTimeKind.Utc);
        var rows = new List<(SlaRisk.Row, double)>(n);
        double Gauss() => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
        T Pick<T>(IList<(T v, double w)> opts)
        {
            var x = rnd.NextDouble() * opts.Sum(o => o.w);
            foreach (var (v, w) in opts) { x -= w; if (x <= 0) return v; }
            return opts[^1].v;
        }
        var prio = new List<(string, double)> { ("Low", 0.25), ("Medium", 0.45), ("High", 0.22), ("Critical", 0.08) };
        var cats = Categories.Select(c => (c, c.Share)).ToList();
        for (var i = 0; i < n; i++)
        {
            // Mesai saatlerinde yoğun, gece ve hafta sonu seyrek
            var day = start.AddDays(rnd.NextDouble() * 540);
            var hourLocal = rnd.NextDouble() < 0.82 ? 9 + rnd.NextDouble() * 9 : rnd.NextDouble() * 24;
            var created = day.Date.AddHours(hourLocal - 3);
            var p = Pick(prio);
            var c = Pick(cats);
            var d = Departments[rnd.Next(Departments.Length)];
            var len = (int)Math.Max(10, Math.Exp(5 + 0.8 * Gauss()));
            // Kuyruk dalgalı: dönem sonları ve ani olaylarda artar
            var wave = 18 + 10 * Math.Sin(2 * Math.PI * (day - start).TotalDays / 30) + 8 * Math.Max(0, Gauss());
            var queue = (int)Math.Max(0, wave);
            var z = PriorityEffect[p] + c.Effect + d.Effect
                    + (SlaRisk.AfterHours(created) ? 0.6 : 0) + (SlaRisk.Weekend(created) ? 0.8 : 0)
                    + 0.9 * (Math.Log(1 + queue) - 3.0) + 0.2 * (Math.Log(len) - 5);
            var prob = 1 / (1 + Math.Exp(-z));
            var breached = rnd.NextDouble() < prob;
            rows.Add((new SlaRisk.Row(created, p, c.Name, d.Name, len, queue, breached), prob));
        }
        return rows;
    }
}

// Gece eğitim: her firma için günde bir kez (yeterli veri varsa)
public sealed class SlaModelTrainer : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<SlaModelTrainer> _log;
    public SlaModelTrainer(IServiceScopeFactory scopes, ILogger<SlaModelTrainer> log) { _scopes = scopes; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(3), ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await using var tx = await db.Database.BeginTransactionAsync(ct);
                var got = await db.Database.SqlQueryRaw<bool>("SELECT pg_try_advisory_xact_lock(7342004) AS \"Value\"").FirstAsync(ct);
                if (got)
                {
                    foreach (var tid in await db.Tenants.Select(t => t.Id).ToListAsync(ct))
                    {
                        var (saved, n, pos) = await SlaRisk.TrainAndSaveAsync(db, tid, "gece", ct: ct);
                        if (saved is not null) _log.LogInformation("SLA modeli eğitildi: firma {Tenant}, {N} talep", tid, n);
                    }
                }
                await tx.CommitAsync(ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { _log.LogWarning(e, "SLA modeli eğitilemedi"); }
            try { await Task.Delay(TimeSpan.FromHours(24), ct); } catch (OperationCanceledException) { return; }
        }
    }
}
