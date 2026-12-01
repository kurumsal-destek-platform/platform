using Platform.Api;
using Xunit;

namespace Platform.UnitTests;

public class AppearanceTests
{
    [Fact] public void HazirTemaKabul() => Assert.Equal("kelebek", Appearance.CleanColor("kelebek"));
    [Fact] public void OzelRenkKucukHarfe() => Assert.Equal("#a1b2c3", Appearance.CleanColor("#A1B2C3"));
    [Fact] public void KisaHexReddedilir() => Assert.Null(Appearance.CleanColor("#abc"));
    [Fact] public void BetikReddedilir() => Assert.Null(Appearance.CleanColor("red;background:url(x)"));
    [Fact] public void BilinmeyenTemaReddedilir() => Assert.Null(Appearance.CleanColor("pembe"));
    [Fact] public void ModKontrolu() { Assert.Equal("dark", Appearance.CleanMode("dark")); Assert.Null(Appearance.CleanMode("night")); }
}
