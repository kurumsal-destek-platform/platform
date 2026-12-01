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
