using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class AssignmentTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), D = Guid.NewGuid();

    private static AssignmentEngine.Person P(Guid id, string name, string[]? exp = null, int open = 0, bool member = true, bool active = true,
        bool leave = false, double vel = 3, int cap = 10) => new(id, name, active, member, exp ?? Array.Empty<string>(), cap, open, leave, vel);

    private static AssignmentEngine.Item Item(string title, params string[] labels) => new(title, "", labels, 3);

    [Fact]
    public void Ineligible_people_are_eliminated_with_a_reason()
    {
        var r = AssignmentEngine.Rank(Item("Sunucu kur"), new[]
        {
            P(A, "Ali", member: false), P(B, "Ayşe", active: false), P(C, "Can", leave: true), P(D, "Deniz", open: 19),
        }, Array.Empty<AssignmentEngine.SimilarDone>());
        Assert.Empty(r.Ranked);
        Assert.Null(r.Best);
        Assert.False(r.Decisive);
        Assert.Equal(new[] { "Proje üyesi değil", "Hesabı pasif", "İzinde", "Kapasitesi dolu (19/20 puan)" }, r.Out.Select(o => o.Reason).ToArray());
        Assert.Equal("Uygun aday yok: herkes elendi.", r.Explanation);
    }

    [Fact]
    public void Capacity_check_includes_the_new_item_points()
    {
        // 17 açık + 3 yeni = 20 → sığar; 18 + 3 = 21 → elenir
        var r = AssignmentEngine.Rank(Item("İş"), new[] { P(A, "Ali", open: 17), P(B, "Ayşe", open: 18) }, Array.Empty<AssignmentEngine.SimilarDone>());
        Assert.Single(r.Ranked);
        Assert.Equal(A, r.Best!.Id);
        Assert.Contains(r.Out, o => o.Id == B);
    }

    [Fact]
    public void Experience_with_similar_done_work_wins()
    {
        var similar = new[]
        {
            new AssignmentEngine.SimilarDone(A, 0.8, "ANK-4", "Yeni VPN sunucularını kur"),
            new AssignmentEngine.SimilarDone(A, 0.6, "ANK-6", "Güvenlik duvarı kurallarını tanımla"),
            new AssignmentEngine.SimilarDone(B, 0.2, "ANK-9", "Kurulum makalesi"),
        };
        var r = AssignmentEngine.Rank(Item("VPN sunucusu kur", "altyapı"), new[] { P(A, "Ali", new[] { "altyapı" }), P(B, "Ayşe") }, similar);
        Assert.Equal(A, r.Best!.Id);
        Assert.Contains(r.Best.Reasons, x => x.StartsWith("Benzer 2 işi bitirdi: ANK-4, ANK-6"));
        Assert.Contains("Uzmanlık: altyapı", r.Best.Reasons);
        Assert.True(r.Best.Experience > r.Ranked[1].Experience);
    }

    [Fact]
    public void Score_is_absolute_so_a_weak_leader_is_not_auto_assigned()
    {
        // Kimsenin deneyimi/uzmanlığı yok, yükleri yüksek: biri öne geçse de puan düşük → otomatik atanmaz
        var r = AssignmentEngine.Rank(Item("Belirsiz iş"), new[] { P(A, "Ali", open: 12, vel: 0), P(B, "Ayşe", open: 16, vel: 0) },
            Array.Empty<AssignmentEngine.SimilarDone>());
        Assert.Equal(A, r.Best!.Id);
        Assert.True(r.Best.Score < AssignmentEngine.AutoMinScore);
        Assert.False(r.Decisive);
        Assert.StartsWith("En iyi aday zayıf", r.Explanation);
    }

    [Fact]
    public void Close_candidates_are_left_to_the_manager()
    {
        var similar = new[] { new AssignmentEngine.SimilarDone(A, 0.9, "X-1", "a"), new AssignmentEngine.SimilarDone(B, 0.9, "X-2", "b") };
        var r = AssignmentEngine.Rank(Item("Sunucu", "altyapı"), new[] { P(A, "Ali", new[] { "altyapı" }), P(B, "Ayşe", new[] { "altyapı" }) }, similar);
        Assert.False(r.Decisive);
        Assert.StartsWith("İlk iki aday çok yakın", r.Explanation);
    }

    [Fact]
    public void Clear_strong_leader_is_decisive()
    {
        var similar = new[]
        {
            new AssignmentEngine.SimilarDone(A, 0.9, "X-1", "a"), new AssignmentEngine.SimilarDone(A, 0.8, "X-2", "b"),
            new AssignmentEngine.SimilarDone(A, 0.7, "X-3", "c"),
        };
        var r = AssignmentEngine.Rank(Item("Sunucu yedekleme", "altyapı", "ağ"), new[] { P(A, "Ali", new[] { "altyapı", "ağ" }, vel: 5), P(B, "Ayşe", open: 10, vel: 2) }, similar);
        Assert.True(r.Decisive, r.Explanation);
        Assert.Equal(A, r.Best!.Id);
        Assert.True(r.Best.Score >= AssignmentEngine.AutoMinScore);
        Assert.True(r.Best.Score - r.RunnerUp!.Value >= AssignmentEngine.AutoMinMargin);
    }

    [Fact]
    public void Lower_load_breaks_otherwise_equal_candidates()
    {
        var r = AssignmentEngine.Rank(Item("İş"), new[] { P(A, "Ali", open: 15), P(B, "Ayşe", open: 2) }, Array.Empty<AssignmentEngine.SimilarDone>());
        Assert.Equal(B, r.Best!.Id);
        Assert.True(r.Ranked[0].Load > r.Ranked[1].Load);
    }

    [Fact]
    public void Score_weights_sum_to_one()
    {
        Assert.Equal(1.0, AssignmentEngine.WExperience + AssignmentEngine.WExpertise + AssignmentEngine.WLoad + AssignmentEngine.WVelocity, 9);
        // Her şeyi tam olan aday 1,0 alır
        var sim = Enumerable.Range(0, 10).Select(i => new AssignmentEngine.SimilarDone(A, 1, $"X-{i}", "x")).ToArray();
        var r = AssignmentEngine.Rank(Item("Sunucu ağ", "altyapı", "ağ"), new[] { P(A, "Ali", new[] { "altyapı", "ağ" }, open: 0, vel: 4) }, sim);
        Assert.Equal(1.0, r.Best!.Score, 2);
    }

    [Fact]
    public void Expertise_matches_labels_and_title_words_case_insensitively()
    {
        var terms = AssignmentEngine.ItemTerms(new AssignmentEngine.Item("VERİTABANI indeksini düzelt", "", new[] { "Performans" }, 3));
        Assert.Equal(1.0, AssignmentEngine.ExpertiseMatch(new[] { "veritabanı", "performans" }, terms));
        Assert.Equal(0.5, AssignmentEngine.ExpertiseMatch(new[] { "Veritabanı", "arayüz" }, terms));
        Assert.Equal(0.0, AssignmentEngine.ExpertiseMatch(Array.Empty<string>(), terms));
    }

    [Fact]
    public void Capacity_filter_can_be_disabled_for_offline_evaluation()
    {
        var r = AssignmentEngine.Rank(Item("İş"), new[] { P(A, "Ali", open: 40) }, Array.Empty<AssignmentEngine.SimilarDone>(), capacityFilter: false);
        Assert.Single(r.Ranked);
        Assert.Equal(0, r.Best!.Load);
    }

    // ---- Ölçüm (sentetik geçmiş)
    [Fact]
    public void Engine_beats_least_loaded_and_random_on_synthetic_history()
    {
        var (items, team) = AssignmentSim.Generate(600, seed: 42);
        var s = AssignmentEval.Evaluate(items, team);
        var engine = s.Single(x => x.Method == "ESENN atama motoru");
        var least = s.Single(x => x.Method == "En az yüklü kişiye ata");
        var random = s.Single(x => x.Method == "Rastgele");
        Assert.Equal(560, engine.Evaluated);
        Assert.True(engine.Top1 >= least.Top1 + 0.08, $"motor {engine.Top1} / en az yüklü {least.Top1}");
        Assert.True(engine.Top3 > least.Top3, $"motor {engine.Top3} / en az yüklü {least.Top3}");
        Assert.True(least.Top1 > random.Top1);
    }

    [Fact]
    public void History_alone_without_declared_expertise_still_beats_baseline()
    {
        var (items, team) = AssignmentSim.Generate(600, seed: 42);
        var noExp = AssignmentEval.Evaluate(items, team, useExpertise: false);
        Assert.True(noExp[0].Top1 > noExp[1].Top1, $"{noExp[0].Top1} / {noExp[1].Top1}");
    }

    [Fact]
    public void Evaluation_uses_only_the_past()
    {
        // İlk 40 iş ısınma; her iş yalnızca kendinden önce bitmiş işleri görür
        var (items, team) = AssignmentSim.Generate(60, seed: 1);
        Assert.Equal(20, AssignmentEval.Evaluate(items, team)[0].Evaluated);
        Assert.Equal(0, AssignmentEval.Evaluate(items, team, warmup: 60)[0].Evaluated);
    }

    // ---- Monte Carlo
    [Fact]
    public void Forecast_is_certain_when_history_is_constant()
    {
        var h = Enumerable.Repeat(2.0, 30).ToArray();
        Assert.Equal(1.0, SprintPlanning.Simulate(h, 10, 5).Probability);   // 5 gün × 2 = 10
        Assert.Equal(0.0, SprintPlanning.Simulate(h, 10, 4).Probability);
        Assert.Equal(5, SprintPlanning.Simulate(h, 10, 4).P50Days);
    }

    [Fact]
    public void Forecast_probability_rises_with_more_days()
    {
        var h = new double[] { 0, 0, 3, 5, 0, 8, 2, 0, 0, 5, 3, 0, 1, 0 };
        var p5 = SprintPlanning.Simulate(h, 15, 5, seed: 3).Probability;
        var p10 = SprintPlanning.Simulate(h, 15, 10, seed: 3).Probability;
        var p20 = SprintPlanning.Simulate(h, 15, 20, seed: 3).Probability;
        Assert.True(p5 < p10 && p10 < p20, $"{p5} {p10} {p20}");
        Assert.InRange(p10, 0.05, 0.95);
        var f = SprintPlanning.Simulate(h, 15, 10, seed: 3);
        Assert.True(f.P85Days >= f.P50Days);
        Assert.Equal(10_000, f.Simulations);
    }

    [Fact]
    public void Forecast_with_nothing_left_is_done()
    {
        var f = SprintPlanning.Simulate(new double[] { 1, 2 }, 0, 3);
        Assert.Equal(1.0, f.Probability);
        Assert.Equal(0, f.P50Days);
    }

    [Fact]
    public void Forecast_with_zero_history_never_finishes()
    {
        var f = SprintPlanning.Simulate(new double[] { 0, 0, 0 }, 5, 10, simulations: 200);
        Assert.Equal(0.0, f.Probability);
        Assert.Null(f.P50Days);
    }

    [Fact]
    public void Forecast_is_reproducible_with_the_same_seed()
    {
        var h = new double[] { 0, 1, 4, 0, 2, 6, 0 };
        Assert.Equal(SprintPlanning.Simulate(h, 20, 9, seed: 5), SprintPlanning.Simulate(h, 20, 9, seed: 5));
    }
}
