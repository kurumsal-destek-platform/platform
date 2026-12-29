using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Platform.Domain;
using Platform.Infrastructure;

namespace Platform.Api;

// Akıllı görev atama (docs/AKILLI-ATAMA.md).
//  1) Eleme: proje üyesi olmayan, pasif, izinli ya da kapasitesi dolan kişi aday olamaz.
//  2) Puan: benzer iş deneyimi, uzmanlık, mevcut yük ve hız birlikte; her biri 0–1, ağırlıklı toplam MUTLAK puan.
//     (Adayların birbirine göre sırasından üretilen "uyum yüzdesi" değil: zayıf adaylar arasında en iyisi yüksek görünmez.)
//  3) Karar: puan eşiği geçiyor VE ikinci adayla fark belirginse otomatik atanabilir; değilse yöneticiye öneri.
public static class AssignmentEngine
{
    public const double WExperience = 0.40, WExpertise = 0.25, WLoad = 0.20, WVelocity = 0.15;
    public const double AutoMinScore = 0.55;     // otomatik atama için en düşük mutlak puan
    public const double AutoMinMargin = 0.12;    // ikinci adaydan en az bu kadar önde olmalı
    public const int DefaultPoints = 3;          // puanı girilmemiş iş
    public const int SprintWeeks = 2;            // kapasite penceresi: haftalık kapasite × 2

    // ---- Girdi modeli (veritabanından bağımsız; test edilebilir)
    public sealed record Person(Guid Id, string Name, bool Active, bool IsMember, string[] Expertise, int WeeklyCapacity,
        int OpenPoints, bool OnLeave, double PointsPerWeek);

    public sealed record SimilarDone(Guid AssigneeId, double Similarity, string Key, string Title);

    public sealed record Item(string Title, string Description, string[] Labels, int? StoryPoints);

    public sealed record Candidate(Guid Id, string Name, double Score, double Experience, double Expertise, double Load, double Velocity,
        int OpenPoints, int Capacity, IReadOnlyList<string> Reasons);

    public sealed record Eliminated(Guid Id, string Name, string Reason);

    public sealed record Result(IReadOnlyList<Candidate> Ranked, IReadOnlyList<Eliminated> Out, bool Decisive, string Explanation)
    {
        public Candidate? Best => Ranked.Count > 0 ? Ranked[0] : null;
        public double? RunnerUp => Ranked.Count > 1 ? Ranked[1].Score : null;
    }

    public static int Capacity(Person p) => Math.Max(1, p.WeeklyCapacity) * SprintWeeks;

    // capacityFilter=false: kapasite elemesi yapılmaz (geçmiş ölçümünde tarihsel kapasite bilinmediği için); yük yine puana girer
    public static Result Rank(Item item, IReadOnlyList<Person> people, IReadOnlyList<SimilarDone> similar, bool capacityFilter = true)
    {
        var points = item.StoryPoints is int sp && sp > 0 ? sp : DefaultPoints;
        var outList = new List<Eliminated>();
        var pool = new List<Person>();
        foreach (var p in people)
        {
            if (!p.IsMember) outList.Add(new(p.Id, p.Name, "Proje üyesi değil"));
            else if (!p.Active) outList.Add(new(p.Id, p.Name, "Hesabı pasif"));
            else if (p.OnLeave) outList.Add(new(p.Id, p.Name, "İzinde"));
            else if (capacityFilter && p.OpenPoints + points > Capacity(p)) outList.Add(new(p.Id, p.Name, $"Kapasitesi dolu ({p.OpenPoints}/{Capacity(p)} puan)"));
            else pool.Add(p);
        }

        var terms = ItemTerms(item);
        var maxVel = pool.Count == 0 ? 0 : pool.Max(p => p.PointsPerWeek);
        var ranked = new List<Candidate>();
        foreach (var p in pool)
        {
            var mine = similar.Where(s => s.AssigneeId == p.Id).OrderByDescending(s => s.Similarity).ToList();
            // Deneyim: benzer bitmiş işlerin benzerlik toplamı, doygunlaşan ölçek (3 güçlü benzer iş ≈ 0,9)
            var exp = 1 - Math.Exp(-mine.Sum(s => s.Similarity) * 1.5);
            var expertise = ExpertiseMatch(p.Expertise, terms);
            var load = 1 - Math.Clamp((double)p.OpenPoints / Capacity(p), 0, 1);
            var vel = maxVel <= 0 ? 0.5 : p.PointsPerWeek / maxVel;   // geçmiş yoksa nötr
            var score = WExperience * exp + WExpertise * expertise + WLoad * load + WVelocity * vel;

            var reasons = new List<string>();
            if (mine.Count > 0)
                reasons.Add($"Benzer {mine.Count} işi bitirdi: {string.Join(", ", mine.Take(2).Select(s => s.Key))}");
            var hits = p.Expertise.Where(e => terms.Contains(Norm(e))).ToList();
            if (hits.Count > 0) reasons.Add($"Uzmanlık: {string.Join(", ", hits.Take(3))}");
            reasons.Add($"Yük: {p.OpenPoints}/{Capacity(p)} puan");
            if (p.PointsPerWeek > 0) reasons.Add($"Hız: haftada ~{p.PointsPerWeek:0.#} puan");
            ranked.Add(new Candidate(p.Id, p.Name, Math.Round(score, 3), Math.Round(exp, 3), Math.Round(expertise, 3), Math.Round(load, 3),
                Math.Round(vel, 3), p.OpenPoints, Capacity(p), reasons));
        }
        ranked = ranked.OrderByDescending(c => c.Score).ThenBy(c => c.OpenPoints).ThenBy(c => c.Name, StringComparer.Ordinal).ToList();

        var best = ranked.FirstOrDefault();
        var second = ranked.Skip(1).FirstOrDefault();
        var margin = best is null ? 0 : best.Score - (second?.Score ?? 0);
        var decisive = best is not null && best.Score >= AutoMinScore && margin >= AutoMinMargin;
        var why = best is null ? "Uygun aday yok: herkes elendi."
            : decisive ? $"{best.Name} açık ara önde (puan {best.Score:0.00}, fark {margin:0.00})."
            : best.Score < AutoMinScore ? $"En iyi aday zayıf (puan {best.Score:0.00} < {AutoMinScore:0.00}); yönetici karar vermeli."
            : $"İlk iki aday çok yakın (fark {margin:0.00} < {AutoMinMargin:0.00}); yönetici karar vermeli.";
        return new Result(ranked, outList, decisive, why);
    }

    public static string Norm(string s) => TextSim.Stem(s.Trim().ToLower(new System.Globalization.CultureInfo("tr-TR")));

    public static HashSet<string> ItemTerms(Item item)
    {
        var set = new HashSet<string>(item.Labels.Select(Norm));
        foreach (var w in TextSim.Words(item.Title + " " + item.Description)) set.Add(TextSim.Stem(w));
        return set;
    }

    // Uzmanlık alanlarından kaçı işte geçiyor (etiket ya da başlık/açıklama kelimesi). 2 eşleşme tam puan.
    public static double ExpertiseMatch(string[] expertise, HashSet<string> terms)
    {
        if (expertise.Length == 0 || terms.Count == 0) return 0;
        var hits = expertise.Count(e => terms.Contains(Norm(e)) || TextSim.Words(e).Any(w => terms.Contains(TextSim.Stem(w))));
        return Math.Min(1, hits / 2.0);
    }

    // ---- Veritabanından girdi toplama
    public static async Task<List<Person>> PeopleAsync(AppDbContext db, Guid projectId, DateTime now, IReadOnlyDictionary<Guid, int>? extraLoad = null)
    {
        var members = await db.ProjectMembers.Where(m => m.ProjectId == projectId).Select(m => m.UserId).ToListAsync();
        var users = await db.Users.Where(u => members.Contains(u.Id)).ToListAsync();
        var today = now.Date;
        var leave = (await db.UserAbsences.Where(a => members.Contains(a.UserId) && a.From <= today && a.To >= today)
            .Select(a => a.UserId).ToListAsync()).ToHashSet();
        // Açık yük: kişinin TÜM projelerdeki bitmemiş işleri (bir kişi iki projede de çalışıyor olabilir)
        var open = await db.WorkItems.Where(w => w.AssigneeId != null && members.Contains(w.AssigneeId.Value) && w.Status != WorkItemStatus.Done && w.Type != "Epic")
            .GroupBy(w => w.AssigneeId!.Value).Select(g => new { g.Key, P = g.Sum(w => w.StoryPoints ?? DefaultPoints) }).ToListAsync();
        var openMap = open.ToDictionary(x => x.Key, x => x.P);
        // Hız: son 8 haftada bitirilen puan / 8
        var since = now.AddDays(-56);
        var done = await db.WorkItems.Where(w => w.AssigneeId != null && members.Contains(w.AssigneeId.Value) && w.DoneAt >= since && w.Type != "Epic")
            .GroupBy(w => w.AssigneeId!.Value).Select(g => new { g.Key, P = g.Sum(w => w.StoryPoints ?? DefaultPoints) }).ToListAsync();
        var vel = done.ToDictionary(x => x.Key, x => x.P / 8.0);
        return users.Select(u => new Person(u.Id, u.FullName, u.IsActive, true, u.Expertise, u.WeeklyCapacityPoints,
            openMap.GetValueOrDefault(u.Id) + (extraLoad?.GetValueOrDefault(u.Id) ?? 0), leave.Contains(u.Id), vel.GetValueOrDefault(u.Id))).ToList();
    }

    // Benzer bitmiş işler: önce RAG (anlamsal, bge-m3), yoksa kelime benzerliği (yedek)
    public static async Task<(List<SimilarDone> Items, string Source)> SimilarAsync(AppDbContext db, IHttpClientFactory http, IConfiguration cfg,
        WorkItem item, CancellationToken ct = default)
    {
        var done = await db.WorkItems.Where(w => w.ProjectId == item.ProjectId && w.Status == WorkItemStatus.Done && w.AssigneeId != null
                                                 && w.Id != item.Id && w.Type != "Epic")
            .OrderByDescending(w => w.DoneAt).Take(800)
            .Select(w => new { w.Id, w.Key, w.Title, w.Description, w.Labels, w.AssigneeId }).ToListAsync(ct);
        if (done.Count == 0) return (new(), "yok");

        var rag = await RagSimilarAsync(http, cfg, item, ct);
        if (rag is not null)
        {
            var byId = done.ToDictionary(d => d.Id.ToString());
            var list = rag.Where(r => byId.ContainsKey(r.Id) && r.Score >= 0.35)
                .Select(r => { var d = byId[r.Id]; return new SimilarDone(d.AssigneeId!.Value, r.Score, d.Key, d.Title); }).Take(12).ToList();
            return (list, "rag");
        }
        var q = TextSim.Vec(item.Title + " " + string.Join(' ', item.Labels), item.Description);
        var fallback = done.Select(d => new { d, s = TextSim.Cosine(q, TextSim.Vec(d.Title + " " + string.Join(' ', d.Labels), d.Description)) })
            .Where(x => x.s >= 0.15).OrderByDescending(x => x.s).Take(12)
            .Select(x => new SimilarDone(x.d.AssigneeId!.Value, Math.Round(x.s, 3), x.d.Key, x.d.Title)).ToList();
        return (fallback, "kelime");
    }

    private sealed record RagHit(string Id, double Score);

    // Sözleşme (docs/AKILLI-ATAMA.md): POST {Rag:Url}/similar-items → [{ "id": "<WorkItemId>", "score": 0–1 }]
    private static async Task<List<RagHit>?> RagSimilarAsync(IHttpClientFactory http, IConfiguration cfg, WorkItem item, CancellationToken ct)
    {
        var url = cfg["Rag:Url"];
        if (string.IsNullOrEmpty(url)) return null;
        try
        {
            var c = http.CreateClient();
            c.Timeout = TimeSpan.FromSeconds(4);
            using var res = await System.Net.Http.Json.HttpClientJsonExtensions.PostAsJsonAsync(c, $"{url.TrimEnd('/')}/similar-items", new
            {
                tenant_id = item.TenantId.ToString(), project_id = item.ProjectId.ToString(), item_id = item.Id.ToString(),
                title = item.Title, description = item.Description, labels = item.Labels, only_done = true, top_k = 12,
            }, ct);
            if (!res.IsSuccessStatusCode) return null;   // uç yoksa (404) ya da hata: kelime benzerliğine düş
            var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            var arr = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement
                : doc.RootElement.TryGetProperty("items", out var it) ? it : default;
            if (arr.ValueKind != JsonValueKind.Array) return null;
            return arr.EnumerateArray().Select(e => new RagHit(e.GetProperty("id").GetString() ?? "", e.GetProperty("score").GetDouble())).ToList();
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return null; }
    }

    public static Item ItemOf(WorkItem w) => new(w.Title, w.Description, w.Labels, w.StoryPoints);

    // ---- Karar kaydı
    public static AssignmentDecision Record(AppDbContext db, WorkItem w, Result r, string mode, string source)
    {
        var d = new AssignmentDecision
        {
            TenantId = w.TenantId, ProjectId = w.ProjectId, WorkItemId = w.Id, Mode = mode,
            RecommendedId = r.Best?.Id, Score = r.Best?.Score, RunnerUpScore = r.RunnerUp,
            Reasons = JsonSerializer.Serialize(r.Best?.Reasons ?? Array.Empty<string>()),
            Candidates = JsonSerializer.Serialize(new
            {
                source, r.Decisive, r.Explanation,
                ranked = r.Ranked.Select(c => new { c.Id, c.Name, c.Score, c.Experience, c.Expertise, c.Load, c.Velocity }),
                eliminated = r.Out,
            }),
        };
        db.AssignmentDecisions.Add(d);
        return d;
    }

    // Atama değişince: bekleyen öneri kapanır (kabul / başkası), önceki kabul/otomatik karar "sonradan değişti" olur
    public static async Task OnAssignedAsync(AppDbContext db, WorkItem w, Guid? newAssignee, Guid? byUser)
    {
        var now = DateTime.UtcNow;
        var recent = await db.AssignmentDecisions.Where(d => d.WorkItemId == w.Id).OrderByDescending(d => d.CreatedAt).Take(5).ToListAsync();
        foreach (var d in recent)
        {
            if (d.Outcome == AssignmentOutcomes.Pending && newAssignee is Guid na)
            {
                d.Outcome = d.RecommendedId == na ? AssignmentOutcomes.Accepted : AssignmentOutcomes.Overridden;
                d.FinalAssigneeId = na;
                d.DecidedById = byUser;
                d.ResolvedAt = now;
            }
            else if ((d.Outcome is AssignmentOutcomes.Accepted or AssignmentOutcomes.Auto) && d.FinalAssigneeId != newAssignee)
                d.ChangedLater = true;
        }
        w.AutoAssignedAt = null;   // elle atandı: "otomatik" etiketi kalkar
    }
}
