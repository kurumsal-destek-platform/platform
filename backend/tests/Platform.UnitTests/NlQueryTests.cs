using Platform.Api;
using Platform.Domain;
using Xunit;

namespace Platform.UnitTests;

public class NlQueryTests
{
    private static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);   // Salı 13:00 TSİ
    private static readonly string[] Cats = { "Ağ/VPN", "E-posta", "Yazılım/Lisans", "Donanım", "Erişim/Hesap", "Diğer" };
    private static readonly string[] Deps = { "Muhasebe", "IT Destek", "Satış", "İnsan Kaynakları" };
    private static readonly NlQuery.Person Ali = new(Guid.NewGuid(), "Ali Çelik");
    private static readonly NlQuery.Person Ayse = new(Guid.NewGuid(), "Ayşe Demir");
    private static NlFilter P(string q) => NlQuery.Parse(q, Now, Cats, Deps, new[] { Ali, Ayse });

    [Fact]
    public void GecenAyMuhasebedeSlaAsanYazici()
    {
        var f = P("Geçen ay muhasebede SLA'yı aşan yazıcı talepleri");
        Assert.Equal("Geçen ay", f.DateLabel);
        Assert.Equal<DateTime?>(new DateTime(2026, 10, 31, 21, 0, 0), f.From);   // 1 Kasım 00:00 TSİ
        Assert.Equal<DateTime?>(new DateTime(2026, 11, 30, 21, 0, 0), f.To);
        Assert.Equal(new[] { "Muhasebe" }, f.Departments.ToArray());
        Assert.Equal(new[] { "Donanım" }, f.Categories.ToArray());
        Assert.True(f.SlaBreached);
    }

    [Fact]
    public void BuHaftaAcikVpnKategoriyeGore()
    {
        var f = P("bu hafta açık VPN talepleri kategoriye göre");
        Assert.Equal<DateTime?>(new DateTime(2026, 12, 20, 21, 0, 0), f.From);   // Pazartesi 21 Aralık 00:00 TSİ
        Assert.Equal(Sla.OpenStatuses, f.Statuses.ToArray());
        Assert.Contains("Ağ/VPN", f.Categories);
        Assert.Equal("category", f.GroupBy);
    }

    [Fact]
    public void SonOnGunKisiyeAtanan()
    {
        var f = P("son 10 gün Ali'nin baktığı kritik talepler");
        Assert.Equal("Son 10 gün", f.DateLabel);
        Assert.Equal(Ali.Id, f.AssigneeId);
        Assert.Contains("Critical", f.Priorities);
    }

    [Fact]
    public void AcanKisi()
    {
        var f = P("Ayşe Demir'in açtığı çözülen talepler");
        Assert.Equal(Ayse.Id, f.ReporterId);
        Assert.Null(f.AssigneeId);
        Assert.Contains(TicketStatus.Resolved, f.Statuses);
    }

    [Fact]
    public void AyAdiVeOrtalamaSure()
    {
        var f = P("kasım ayında e-posta sorunlarının ortalama çözüm süresi");
        Assert.Equal<DateTime?>(new DateTime(2026, 10, 31, 21, 0, 0), f.From);
        Assert.Contains("E-posta", f.Categories);
        Assert.Equal("avg_resolution_hours", f.Metric);
    }

    [Fact]
    public void GelecekAyGecenYilSayilir() => Assert.Equal<DateTime?>(new DateTime(2026, 2, 28, 21, 0, 0), P("mart talepleri").From);   // Mart 2026

    [Fact]
    public void OnayBekleyenVeAtanmamis()
    {
        var f = P("onay bekleyen atanmamış talepler");
        Assert.Equal(new[] { TicketStatus.PendingApproval }, f.Statuses.ToArray());
        Assert.True(f.Unassigned);
    }

    [Fact]
    public void AnlasilmayanSoru() => Assert.False(P("merhaba nasılsın").Understood);

    [Fact]
    public void KisaDepartmanAdiYanlisEslesmez() => Assert.Empty(P("itiraz edilen talepler").Departments);
}

public class RetentionTests
{
    [Fact]
    public void KisiselMetinSilinirSayilarKalir()
    {
        var t = new Ticket
        {
            Title = "TC'm ile giriş yapamıyorum", Description = "Ayşe Demir, 0532…", Category = "Erişim/Hesap", Priority = "High",
            ResolutionNote = "Şifre sıfırlandı", CsatRating = 5, CsatComment = "Teşekkürler Ali", FormData = "{\"x\":\"y\"}",
            Watchers = new[] { Guid.NewGuid() }, ResolvedAt = DateTime.UtcNow,
        };
        RetentionService.Redact(t);
        Assert.Equal("[Saklama süresi doldu] Erişim/Hesap", t.Title);
        Assert.Equal("", t.Description);
        Assert.Null(t.ResolutionNote);
        Assert.Null(t.CsatComment);
        Assert.Null(t.FormData);
        Assert.Empty(t.Watchers);
        Assert.Equal(5, t.CsatRating);          // rapor için kalır
        Assert.Equal("High", t.Priority);
        Assert.NotNull(t.RedactedAt);
    }
}
