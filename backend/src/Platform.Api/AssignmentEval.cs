namespace Platform.Api;

// Atama motorunun ölçümü (docs/AKILLI-ATAMA.md): geçmiş işlerde gerçek atananı gizle, sistem kaçıncı sırada öneriyor?
// Her iş kendi açılış anındaki durumla değerlendirilir: o ana kadar BİTMİŞ işler deneyim, o an AÇIK işler yük sayılır
// (gelecekten bilgi sızmaz). Karşılaştırma: "en az yüklü kişiye ata" ve rastgele seçim.
public static class AssignmentEval
{
    public sealed record HistItem(Guid Id, string Key, string Title, string Description, string[] Labels, int Points,
        DateTime CreatedAt, DateTime DoneAt, Guid Assignee);

    public sealed record Member(Guid Id, string Name, string[] Expertise, int WeeklyCapacity);

    public sealed record Score(string Method, int Evaluated, double Top1, double Top3);

    public static List<Score> Evaluate(IReadOnlyList<HistItem> history, IReadOnlyList<Member> team, int warmup = 40, bool useExpertise = true, int seed = 7)
    {
        var items = history.OrderBy(h => h.CreatedAt).ToList();
        var rnd = new Random(seed);
        int n = 0, e1 = 0, e3 = 0, l1 = 0, l3 = 0, r1 = 0, r3 = 0;
        var vecs = items.ToDictionary(h => h.Id, h => TextSim.Vec(h.Title + " " + string.Join(' ', h.Labels), h.Description));
        for (var i = warmup; i < items.Count; i++)
        {
            var it = items[i];
            var t = it.CreatedAt;
            var past = items.Take(i);
            var doneBefore = past.Where(p => p.DoneAt <= t).ToList();
            var openAt = past.Where(p => p.DoneAt > t).GroupBy(p => p.Assignee).ToDictionary(g => g.Key, g => g.Sum(p => p.Points));
            var vel = doneBefore.Where(p => p.DoneAt >= t.AddDays(-56)).GroupBy(p => p.Assignee).ToDictionary(g => g.Key, g => g.Sum(p => p.Points) / 8.0);
            var people = team.Select(m => new AssignmentEngine.Person(m.Id, m.Name, true, true, useExpertise ? m.Expertise : Array.Empty<string>(),
                m.WeeklyCapacity, openAt.GetValueOrDefault(m.Id), false, vel.GetValueOrDefault(m.Id))).ToList();
            var q = vecs[it.Id];
            var similar = doneBefore.Select(p => new { p, s = TextSim.Cosine(q, vecs[p.Id]) }).Where(x => x.s >= 0.15)
                .OrderByDescending(x => x.s).Take(12).Select(x => new AssignmentEngine.SimilarDone(x.p.Assignee, x.s, x.p.Key, x.p.Title)).ToList();
            var ranked = AssignmentEngine.Rank(new AssignmentEngine.Item(it.Title, it.Description, it.Labels, it.Points), people, similar,
                capacityFilter: false).Ranked.Select(c => c.Id).ToList();

            var least = team.OrderBy(m => openAt.GetValueOrDefault(m.Id)).ThenBy(_ => rnd.Next()).Select(m => m.Id).ToList();
            var random = team.OrderBy(_ => rnd.Next()).Select(m => m.Id).ToList();
            n++;
            if (ranked.Take(1).Contains(it.Assignee)) e1++;
            if (ranked.Take(3).Contains(it.Assignee)) e3++;
            if (least.Take(1).Contains(it.Assignee)) l1++;
            if (least.Take(3).Contains(it.Assignee)) l3++;
            if (random.Take(1).Contains(it.Assignee)) r1++;
            if (random.Take(3).Contains(it.Assignee)) r3++;
        }
        double P(int x) => n == 0 ? 0 : Math.Round((double)x / n, 3);
        return new List<Score>
        {
            new(useExpertise ? "ESENN atama motoru" : "ESENN (uzmanlık listesi olmadan, sadece geçmiş)", n, P(e1), P(e3)),
            new("En az yüklü kişiye ata", n, P(l1), P(l3)),
            new("Rastgele", n, P(r1), P(r3)),
        };
    }
}

// Sentetik proje geçmişi: ölçüm için (demo verisinde yalnızca 33 iş var). Sonuçlar SENTETİK olarak sunulmalı.
// Varsayımlar (docs/AKILLI-ATAMA.md): her konu alanının bir ya da iki uzmanı var; işlerin ~%65'i uzmana, ~%20'si o an en az
// yüklü kişiye (iş yükü dengeleme), ~%15'i rastgele birine gider. Uzmanlar daha hızlı bitirir.
public static class AssignmentSim
{
    public static readonly (string Area, string[] Words, string[] Labels)[] Areas =
    {
        ("altyapı", new[] { "sunucu", "yük dengeleyici", "ağ", "güvenlik duvarı", "yedekleme", "sanal makine" }, new[] { "altyapı", "ağ" }),
        ("güvenlik", new[] { "sertifika", "MFA", "yetki", "şifreleme", "sızma testi", "erişim politikası" }, new[] { "güvenlik" }),
        ("veritabanı", new[] { "sorgu", "indeks", "migration", "rapor tablosu", "yedek geri yükleme", "performans" }, new[] { "veritabanı" }),
        ("arayüz", new[] { "ekran", "form", "buton", "tema", "mobil görünüm", "erişilebilirlik" }, new[] { "arayüz", "frontend" }),
        ("doküman", new[] { "kılavuz", "SSS", "eğitim videosu", "bilgi bankası makalesi", "duyuru", "süreç belgesi" }, new[] { "doküman" }),
        ("entegrasyon", new[] { "ERP", "API", "webhook", "e-posta bağlantısı", "SSO", "veri aktarımı" }, new[] { "entegrasyon", "api" }),
    };

    static readonly string[] Verbs = { "Yeni {0} hazırla", "{0} hatasını düzelt", "{0} için iyileştirme yap", "{0} kurulumu", "{0} gözden geçir", "{0} güncelle" };

    public static (List<AssignmentEval.HistItem> Items, List<AssignmentEval.Member> Team) Generate(int count = 600, int seed = 42)
    {
        var rnd = new Random(seed);
        string[] names = { "Ali", "Mehmet", "Ayşe", "Emre", "Zeynep", "Selin" };
        // Her kişinin 1–2 uzmanlık alanı
        var expertise = new[] { new[] { "altyapı", "güvenlik" }, new[] { "veritabanı", "entegrasyon" }, new[] { "doküman" },
                                new[] { "arayüz" }, new[] { "güvenlik", "entegrasyon" }, new[] { "arayüz", "doküman" } };
        var team = names.Select((n, i) => new AssignmentEval.Member(Guid.NewGuid(), n, expertise[i], 10)).ToList();
        var start = new DateTime(2025, 6, 2, 8, 0, 0, DateTimeKind.Utc);
        var items = new List<AssignmentEval.HistItem>();
        for (var i = 0; i < count; i++)
        {
            var area = Areas[rnd.Next(Areas.Length)];
            var word = area.Words[rnd.Next(area.Words.Length)];
            var title = string.Format(Verbs[rnd.Next(Verbs.Length)], word);
            var labels = rnd.NextDouble() < 0.7 ? new[] { area.Labels[rnd.Next(area.Labels.Length)] } : Array.Empty<string>();
            var desc = rnd.NextDouble() < 0.5 ? $"{word} ile ilgili {area.Words[rnd.Next(area.Words.Length)]} kontrol edilecek." : "";
            var points = new[] { 1, 2, 3, 3, 5, 5, 8 }[rnd.Next(7)];
            var created = start.AddHours(i * 6.5 + rnd.NextDouble() * 4);
            var open = items.Where(x => x.DoneAt > created).GroupBy(x => x.Assignee).ToDictionary(g => g.Key, g => g.Sum(x => x.Points));
            var experts = team.Where(m => m.Expertise.Contains(area.Area)).ToList();
            AssignmentEval.Member who;
            var roll = rnd.NextDouble();
            if (roll < 0.65 && experts.Count > 0) who = experts.OrderBy(m => open.GetValueOrDefault(m.Id)).ThenBy(_ => rnd.Next()).First();
            else if (roll < 0.85) who = team.OrderBy(m => open.GetValueOrDefault(m.Id)).ThenBy(_ => rnd.Next()).First();
            else who = team[rnd.Next(team.Count)];
            var speed = who.Expertise.Contains(area.Area) ? 0.8 : 1.4;   // uzman daha hızlı
            var done = created.AddDays(points * speed * (0.6 + rnd.NextDouble()));
            items.Add(new AssignmentEval.HistItem(Guid.NewGuid(), $"SIM-{i + 1}", title, desc, labels, points, created, done, who.Id));
        }
        return (items, team);
    }
}
