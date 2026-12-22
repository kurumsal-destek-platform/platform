using System.IO.Compression;
using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class XlsxTests
{
    private static Dictionary<string, string> Unzip(byte[] b)
    {
        using var z = new ZipArchive(new MemoryStream(b));
        return z.Entries.ToDictionary(e => e.FullName, e => new StreamReader(e.Open()).ReadToEnd());
    }

    [Fact]
    public void GecerliPaket()
    {
        var x = Unzip(Xlsx.Build("Rapor", "Başlık", new List<Xlsx.Column> { new("A"), new("B", Xlsx.Kind.Number) }, new[] { new object?[] { "x", 1.5 } }));
        foreach (var part in new[] { "[Content_Types].xml", "_rels/.rels", "xl/workbook.xml", "xl/_rels/workbook.xml.rels", "xl/styles.xml", "xl/worksheets/sheet1.xml" })
            Assert.True(x.ContainsKey(part), part);
        Assert.Contains("<v>1.5</v>", x["xl/worksheets/sheet1.xml"]);
    }

    [Fact]
    public void FormulCalismaz()
    {
        var sheet = Unzip(Xlsx.Build("R", null, new List<Xlsx.Column> { new("A") }, new[] { new object?[] { "=cmd|' /C calc'!A0" } }))["xl/worksheets/sheet1.xml"];
        Assert.Contains("t=\"inlineStr\"", sheet);
        Assert.DoesNotContain("<f>", sheet);
    }

    [Fact] public void KontrolKarakteriAtilir() => Assert.Equal("ab&lt;c", Xlsx.Esc("a\u0001b<c"));
    [Fact] public void SutunHarfi() { Assert.Equal("A", Xlsx.Col(0)); Assert.Equal("Z", Xlsx.Col(25)); Assert.Equal("AA", Xlsx.Col(26)); Assert.Equal("AN", Xlsx.Col(39)); }
    [Fact] public void SayfaAdi() { Assert.Equal("Talep listesi   test", Xlsx.SheetName("Talep listesi: [test]")); Assert.Equal(31, Xlsx.SheetName(new string('x', 40)).Length); }
}

public class ReportRuleTests
{
    [Fact]
    public void SlaUyumu()
    {
        var due = new DateTime(2026, 12, 1, 12, 0, 0);
        Assert.Equal(true, Reports.ResolutionMet(due, due.AddMinutes(-1)));
        Assert.Equal(false, Reports.ResolutionMet(due, due.AddMinutes(1)));
        Assert.Null(Reports.ResolutionMet(null, due));
        Assert.Null(Reports.ResponseMet(due, null));
    }

    [Fact]
    public void TarihAraligiTurkiyeGunu()
    {
        var (from, to) = Reports.Range(new DateTime(2026, 12, 1), new DateTime(2026, 12, 31));
        Assert.Equal(new DateTime(2026, 11, 30, 21, 0, 0), from);   // 1 Aralık 00:00 TSİ
        Assert.Equal(new DateTime(2026, 12, 31, 21, 0, 0), to);     // 31 Aralık dahil
        var (f2, t2) = Reports.Range(new DateTime(2020, 1, 1), new DateTime(2026, 12, 31));
        Assert.True((t2 - f2).TotalDays <= 366 * 2);                // en fazla 2 yıl
    }
}

public class RecurringTests
{
    private static readonly Guid[] People = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()).ToArray();
    private static Recurring.TicketLite T(string title, int person, int daysAgo, string desc = "") =>
        new(Guid.NewGuid(), title, desc, "Ağ/VPN", People[person], DateTime.UtcNow.AddDays(-daysAgo), null, null);

    [Fact]
    public void BenzerTaleplerGruplanir()
    {
        var list = new List<Recurring.TicketLite>
        {
            T("VPN bağlantısı 809 hatası veriyor", 0, 1), T("VPN 809 hatası alıyorum", 1, 2), T("Evden VPN bağlanırken 809 hatası", 2, 3),
            T("VPN 809 hata kodu", 3, 9), T("Yazıcı kağıt sıkıştırıyor", 4, 2), T("Outlook şifre soruyor", 5, 1),
        };
        var groups = Recurring.Group(list);
        Assert.Single(groups);
        Assert.Equal(4, groups[0].Count);
        var c = Recurring.Describe(groups[0], _ => "Muhasebe", DateTime.UtcNow, "keyword");
        Assert.Equal(4, c.People);
        Assert.Equal(3, c.ThisWeek);
        Assert.Equal(1, c.LastWeek);
        Assert.Equal(new[] { "Muhasebe" }, c.Departments);
    }

    [Fact]
    public void AyniKisininTekrariSorunSayilmaz()
    {
        var list = Enumerable.Range(0, 5).Select(i => T("VPN 809 hatası veriyor", 0, i)).ToList();
        Assert.Empty(Recurring.Group(list));   // tek kişi 5 kez yazmış: en az 3 farklı kişi gerekir
    }
}
