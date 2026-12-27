using System.Text.Json;
using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class AiSuggestionTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), Other = Guid.NewGuid();
    private static readonly HashSet<Guid> Allowed = new() { A, B };
    private static AiSuggestions.SuggestionResult Read(object o) => AiSuggestions.Read(JsonSerializer.SerializeToElement(o), Allowed);

    [Fact]
    public void KaynakliOneriOkunur()
    {
        var r = Read(new
        {
            suggestion = new { root_cause = "Eski adres", workaround = "Adresi düzeltin", sources = new[] { new { type = "ticket", id = A.ToString(), title = "Çözüm notu", count = 4 } } },
            mode = "model", article_gap = new { topic = "VPN", ticketIds = new[] { A.ToString(), Other.ToString() } },
        });
        Assert.Equal("Adresi düzeltin", r.Suggestion!.Workaround);
        Assert.Equal(4, r.Suggestion.Sources[0].Count);
        Assert.Equal("model", r.Mode);
        Assert.Equal(new[] { A }, r.ArticleGap!.TicketIds);   // listede olmayan talep kimliği elenir
    }

    [Fact]
    public void KaynaksizOneriGosterilmez()
    {
        Assert.Null(Read(new { suggestion = new { workaround = "Yeniden başlatın", sources = Array.Empty<object>() }, mode = "model" }).Suggestion);
        var foreign = Read(new { suggestion = new { workaround = "x", sources = new[] { new { type = "ticket", id = Other.ToString(), title = "t" } } } });
        Assert.Null(foreign.Suggestion);
        Assert.Equal("none", foreign.Mode);
        Assert.Equal(AiSuggestions.NoSuggestion, foreign.Message);
    }

    [Fact]
    public void BosCevapHataVermez()
    {
        var r = Read(new { suggestion = (object?)null, message = "Öneri yok", article_gap = (object?)null });
        Assert.Null(r.Suggestion);
        Assert.Equal("Öneri yok", r.Message);
    }

    [Fact]
    public void ServisKapaliykenEnSikNot()
    {
        var r = AiSuggestions.FromNotes(new AiSuggestions.Note[] { new(A, "Yeniden kuruldu"), new(B, "Adres düzeltildi"), new(Other, "adres düzeltildi "), new(A, null) });
        Assert.Equal("extract", r.Mode);
        Assert.Equal("Adres düzeltildi", r.Suggestion!.Workaround);
        Assert.Equal(2, r.Suggestion.Sources[0].Count);
        Assert.Null(AiSuggestions.FromNotes(new AiSuggestions.Note[] { new(A, " ") }).Suggestion);
    }
}
