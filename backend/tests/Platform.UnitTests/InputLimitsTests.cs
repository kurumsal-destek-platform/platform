using Platform.Api;
using Platform.Api.Controllers;
using Xunit;

namespace Platform.UnitTests;

public class InputLimitsTests
{
    [Fact] public void NormalTalepGecer() => Assert.Null(InputLimitsFilter.Check(new CreateTicketRequest("VPN bağlanmıyor", "Evden bağlanamıyorum", null, null)));
    [Fact] public void UzunBaslikReddedilir() => Assert.NotNull(InputLimitsFilter.Check(new CreateTicketRequest(new string('a', 201), null, null, null)));
    [Fact] public void DevAciklamaReddedilir() => Assert.NotNull(InputLimitsFilter.Check(new CreateTicketRequest("Başlık", new string('a', 20001), null, null)));
    [Fact] public void UzunSifreReddedilir() => Assert.NotNull(InputLimitsFilter.Check(new LoginRequest("a@b.com", new string('x', 129))));
    [Fact] public void DuzMetinArguman() => Assert.Null(InputLimitsFilter.Check("herhangi"));
}

public class NulCharacterTests
{
    [Fact] public void Query_string_with_nul_is_rejected() => Assert.Equal(InputLimitsFilter.BadChar, InputLimitsFilter.Check("open\0'\"<script>"));
    [Fact] public void Body_field_with_nul_is_rejected() => Assert.NotNull(InputLimitsFilter.Check(new CreateTicketRequest("VPN\0", null, null, null)));
    [Fact] public void Unlimited_field_with_nul_is_rejected() => Assert.NotNull(InputLimitsFilter.Check(new CreateTicketRequest("VPN", null, "Ağ\0", null)));
    [Fact] public void Form_answers_with_nul_are_rejected() =>
        Assert.NotNull(InputLimitsFilter.Check(new CreateTicketRequest("VPN", null, null, null, Fields: new Dictionary<string, string?> { ["cihaz"] = "Laptop\0" })));
    [Fact] public void Normal_text_passes() => Assert.Null(InputLimitsFilter.Check("açık"));
}

public class NestedInputTests
{
    [Fact]
    public void Nul_inside_nested_sections_is_rejected() =>
        Assert.NotNull(InputLimitsFilter.Check(new ImportRequest(new[] { new ImportSection("Başlık", "Metin\0", null) }, false, null)));

    [Fact]
    public void Long_nested_sections_are_allowed() =>
        Assert.Null(InputLimitsFilter.Check(new ImportRequest(new[] { new ImportSection("Kılavuz", new string('a', 30000), null) }, false, null)));

    [Fact]
    public void Normal_nested_sections_pass() =>
        Assert.Null(InputLimitsFilter.Check(new ImportRequest(new[] { new ImportSection("VPN", "Adımlar", "Ağ/VPN") }, true, "kilavuz.pdf")));
}
