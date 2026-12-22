using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class SlaRiskTests
{
    // Her test modeli yeniden eğitir (önbellek yok): mutasyon testinde her mutasyon kendi modelini üretmeli
    private static SlaRisk.Result Train() => SlaRisk.Train(SlaRiskSim.Generate(12_000, seed: 7))!;

    [Fact]
    public void Model_learns_from_simulated_history()
    {
        var sim = Train();
        var m = sim.Metrics;
        // Üst sınır: benzetimin gerçek olasılıklarıyla elde edilecek AUC (aynı test dönemi). Model buna yakın olmalı.
        var truth = SlaRiskSim.GenerateWithTruth(12_000, seed: 7).OrderBy(x => x.Row.CreatedAt).Skip(9600).ToList();
        var oracle = SlaRisk.Auc(truth.Select(x => x.TrueProbability).ToArray(), truth.Select(x => x.Row.Breached ? 1.0 : 0).ToArray());
        Assert.True(m.Auc > 0.68, $"AUC {m.Auc}");
        Assert.True(m.Auc >= 0.95 * oracle, $"AUC {m.Auc}, üst sınır {oracle}");
        Assert.True(m.Recall > 0.5, $"duyarlılık {m.Recall}");
        Assert.True(m.F1 > 0.45, $"F1 {m.F1}");
        Assert.Equal(9600, m.Train);
        Assert.Equal(2400, m.Test);
    }

    [Fact]
    public void Learned_directions_match_the_known_causes()
    {
        var sim = Train();
        double W(string f) => sim.Importances.Single(i => i.Feature == f).Weight;
        Assert.True(W("hafta_sonu") > 0);
        Assert.True(W("mesai_disi") > 0);
        Assert.True(W("kuyruk") > 0);
        Assert.True(W("oncelik:Critical") > W("oncelik:Low"));
        Assert.True(W("kategori:ERP") > W("kategori:E-posta"));
    }

    [Fact]
    public void Risky_ticket_scores_higher_than_easy_ticket()
    {
        var sim = Train();
        var model = sim.Model;
        var saturday = new DateTime(2026, 12, 19, 20, 0, 0, DateTimeKind.Utc);   // cumartesi 23:00 (TR)
        var tuesday = new DateTime(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc);     // salı 11:00 (TR)
        var risky = model.Predict(new SlaRisk.Row(saturday, "Critical", "ERP", "Muhasebe", 900, 60, false));
        var easy = model.Predict(new SlaRisk.Row(tuesday, "Low", "E-posta", "IT Destek", 60, 5, false));
        Assert.True(risky > 0.6, $"riskli {risky}");
        Assert.True(easy < 0.2, $"kolay {easy}");
        var reasons = model.Reasons(new SlaRisk.Row(saturday, "Critical", "ERP", "Muhasebe", 900, 60, false), top: 5);
        Assert.Contains("Hafta sonu açıldı", reasons);
        Assert.Contains("Öncelik: Kritik", reasons);
    }

    [Fact]
    public void Too_little_data_gives_no_model()
    {
        Assert.Null(SlaRisk.Train(SlaRiskSim.Generate(200)));
        var allOk = SlaRiskSim.Generate(1000).Select(r => r with { Breached = false }).ToList();
        Assert.Null(SlaRisk.Train(allOk));
    }

    [Fact]
    public void Test_set_is_the_most_recent_period()
    {
        // Zamana göre ayrım: test verisi eğitimden sonra gelir (geleceği geçmişle tahmin)
        var rows = SlaRiskSim.Generate(2000, seed: 3);
        var sorted = rows.OrderBy(r => r.CreatedAt).ToList();
        var r = SlaRisk.Train(rows)!;
        Assert.Equal(1600, r.Metrics.Train);
        Assert.True(sorted[1599].CreatedAt <= sorted[1600].CreatedAt);
    }

    [Fact]
    public void Auc_is_correct_on_known_cases()
    {
        Assert.Equal(1.0, SlaRisk.Auc(new[] { 0.1, 0.2, 0.8, 0.9 }, new[] { 0.0, 0, 1, 1 }));
        Assert.Equal(0.0, SlaRisk.Auc(new[] { 0.9, 0.8, 0.2, 0.1 }, new[] { 0.0, 0, 1, 1 }));
        Assert.Equal(0.5, SlaRisk.Auc(new[] { 0.5, 0.5, 0.5, 0.5 }, new[] { 0.0, 1, 0, 1 }));
    }

    [Fact]
    public void Turkish_working_hours_are_used()
    {
        Assert.False(SlaRisk.AfterHours(new DateTime(2026, 12, 15, 6, 30, 0, DateTimeKind.Utc)));   // 09:30 TR
        Assert.True(SlaRisk.AfterHours(new DateTime(2026, 12, 15, 15, 30, 0, DateTimeKind.Utc)));   // 18:30 TR
        Assert.True(SlaRisk.Weekend(new DateTime(2026, 12, 19, 22, 0, 0, DateTimeKind.Utc)));       // pazar 01:00 TR
    }

    [Fact]
    public void Model_survives_serialization()
    {
        var sim = Train();
        var m = sim.Model;
        var copy = System.Text.Json.JsonSerializer.Deserialize<SlaRisk.Model>(System.Text.Json.JsonSerializer.Serialize(m))!;
        var row = new SlaRisk.Row(DateTime.UtcNow, "High", "Donanım", "Satış", 300, 20, false);
        Assert.Equal(m.Predict(row), copy.Predict(row), 10);
    }
}
