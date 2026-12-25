using System.Text.Json.Nodes;
using Platform.Api;
using Platform.Domain;
using Xunit;

namespace Platform.UnitTests;

public class DocumentRulesTests
{
    private static Article Old(string section, string body) => new() { Title = section, SectionTitle = section, Body = body };
    private static DocumentRules.Section New(string section, string body) => new(section, body, section, 1);

    [Theory]
    [InlineData("a.pdf", 10, true)]
    [InlineData("A.DOCX", 10, true)]
    [InlineData("a.exe", 10, false)]
    [InlineData("a.pdf.exe", 10, false)]
    [InlineData("a", 10, false)]
    [InlineData(null, 10, false)]
    [InlineData("a.pdf", 0, false)]
    [InlineData("a.pdf", DocumentRules.MaxBytes, true)]
    [InlineData("a.pdf", DocumentRules.MaxBytes + 1, false)]
    public void Dosya_turu_ve_boyutu_denetlenir(string? name, long size, bool ok) => Assert.Equal(ok, DocumentRules.Validate(name, size) is null);

    [Theory]
    [InlineData("../../etc/gizli.txt", "gizli.txt")]
    [InlineData("C:\\belgeler\\el kitabı.pdf", "el kitabı.pdf")]
    [InlineData("a\r\nb.txt", "ab.txt")]
    [InlineData("  ", "belge")]
    public void Dosya_adi_yol_ve_denetim_karakteri_icermez(string given, string expected) => Assert.Equal(expected, DocumentRules.SafeName(given));

    [Fact]
    public void Uzun_dosya_adi_uzantisini_korur()
    {
        var n = DocumentRules.SafeName(new string('a', 400) + ".pdf");
        Assert.True(n.Length <= 200);
        Assert.EndsWith(".pdf", n);
    }

    [Fact]
    public void Ayni_icerik_ayni_ozeti_verir()
    {
        Assert.Equal(DocumentRules.Hash(new byte[] { 1, 2 }), DocumentRules.Hash(new byte[] { 1, 2 }));
        Assert.NotEqual(DocumentRules.Hash(new byte[] { 1, 2 }), DocumentRules.Hash(new byte[] { 1, 3 }));
        Assert.Equal(64, DocumentRules.Hash(Array.Empty<byte>()).Length);
    }

    [Fact]
    public void Yeni_surumde_yalnizca_degisen_bolumler_guncellenir()
    {
        var old = new[] { Old("VPN", "adım 1"), Old("Yazıcı", "toner deposu"), Old("Eski", "kalkacak") };
        var d = DocumentRules.Diff(old, new[] { New("VPN", "adım  1\n"), New("Yazıcı", "toner 2. katta"), New("Wifi", "ağ adı") });
        Assert.Same(old[0], Assert.Single(d.Unchanged));      // boşluk farkı değişiklik değildir
        Assert.Same(old[1], Assert.Single(d.Updated).Old);
        Assert.Equal("Wifi", Assert.Single(d.Added).Title);
        Assert.Same(old[2], Assert.Single(d.Removed));
    }

    [Fact]
    public void Ayni_baslikli_iki_bolum_birbirine_karismaz()
    {
        var old = new[] { Old("Notlar", "birinci"), Old("Notlar", "ikinci") };
        var d = DocumentRules.Diff(old, new[] { New("Notlar", "ikinci"), New("Notlar", "yeni birinci") });
        Assert.Same(old[1], Assert.Single(d.Unchanged));
        Assert.Same(old[0], Assert.Single(d.Updated).Old);
        Assert.Empty(d.Added);
        Assert.Empty(d.Removed);
    }
}

public class AssistantAnswerTests
{
    private static JsonObject J(string s) => JsonNode.Parse(s)!.AsObject();

    [Theory]
    [InlineData("""{"answered":true,"outcome":"conflict"}""", "conflict")]
    [InlineData("""{"answered":false,"outcome":"insufficient"}""", "insufficient")]
    [InlineData("""{"answered":true}""", "answered")]
    [InlineData("""{"answered":false,"reason":"llm_no_info"}""", "insufficient")]
    [InlineData("""{"answered":false,"reason":"blocked"}""", "blocked")]
    [InlineData("""{"answered":false,"outcome":"uydurma"}""", "no_source")]
    [InlineData("""{}""", "no_source")]
    public void Sonuc_turu_okunur(string json, string expected) => Assert.Equal(expected, AssistantAnswer.Outcome(J(json)));

    [Fact]
    public void Kimligi_bozuk_kaynak_gorulebilir_sayilmaz()
    {
        var id = Guid.NewGuid();
        var s = AssistantAnswer.Sources(J($$"""{"sources":[{"source_id":"{{id}}","source_type":"ticket"},{"source_id":"x"},{"title":"yok"}]}"""));
        Assert.Equal(new[] { ("ticket", id), ("article", Guid.Empty), ("article", Guid.Empty) }, s);
        Assert.Empty(AssistantAnswer.Sources(J("{}")));
    }

    [Fact]
    public void Gecmise_kaynak_metni_yazilmaz()
    {
        var s = AssistantAnswer.SourcesJson(J("""{"sources":[{"source_id":"1","title":"VPN","excerpt":"uzun metin","page":3}]}"""));
        Assert.DoesNotContain("uzun metin", s);
        Assert.Contains("\"page\":3", s);
    }

    [Fact]
    public void Yuzdelik_en_yakin_sirayi_verir()
    {
        Assert.Null(AssistantAnswer.Percentile(Array.Empty<int>(), 0.95));
        Assert.Equal(95, AssistantAnswer.Percentile(Enumerable.Range(1, 100).ToArray(), 0.95));
        Assert.Equal(7, AssistantAnswer.Percentile(new[] { 7 }, 0.95));
    }
}

public class RecurringEvidenceTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
    private static Recurring.TicketLite T(string title, double daysAgo, string desc = "") =>
        new(Guid.NewGuid(), title, desc, "Ağ", Guid.NewGuid(), Now.AddDays(-daysAgo), null, null);

    [Fact]
    public void Haftalik_seri_eskiden_yeniye()
    {
        var w = Recurring.Weekly(new[] { T("a", 0), T("a", 6.9), T("a", 7.1), T("a", 55), T("a", 57) }, Now);
        Assert.Equal(new[] { 1, 0, 0, 0, 0, 0, 1, 2 }, w);
    }

    [Theory]
    [InlineData(new[] { 0, 0, 1, 1, 4 }, 4.0)]
    [InlineData(new[] { 0, 0, 2, 2, 3 }, null)]   // iki kattan az
    [InlineData(new[] { 0, 0, 1, 1, 2 }, null)]   // üçten az talep
    [InlineData(new[] { 0, 0, 0, 0, 9 }, null)]   // yeni sorun: karşılaştıracak geçmiş yok
    public void Artis_onceki_haftalara_gore_hesaplanir(int[] weekly, double? expected) => Assert.Equal(expected, Recurring.Spike(weekly));

    [Fact]
    public void Hata_kodlari_ve_ortak_kelimeler_kanit_olur()
    {
        Assert.Equal(new[] { "0x8004010F" }, Recurring.CodesIn("Outlook 0x8004010f veriyor"));
        Assert.Equal(new[] { "809" }, Recurring.CodesIn("VPN hata 809, 809 hatası"));
        Assert.Equal(new[] { "ERP-3307" }, Recurring.CodesIn("raporda ERP-3307 çıktı"));
        Assert.Empty(Recurring.CodesIn("dahili 1500'ü aradım, kat 3"));
        var g = new List<Recurring.TicketLite> { T("VPN hata 809", 1), T("VPN bağlanmıyor", 2, "hata 809"), T("Evden VPN yok", 3) };
        Assert.Equal(2, Assert.Single(Recurring.ErrorCodes(g)).Count);
        Assert.Contains("vpn", Recurring.CommonTerms(g));
    }
}
