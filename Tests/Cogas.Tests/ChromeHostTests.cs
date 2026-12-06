using Cogas.Models;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class ChromeHostTests
{
    [Fact]
    public void ClassicMapsToItsClass() =>
        Assert.Equal("chrome-classic", ChromeHost.ClassFor(ChromeStyle.Classic));

    [Fact]
    public void EveryStyleHasADistinctClass()
    {
        var classes = Enum.GetValues<ChromeStyle>().Select(ChromeHost.ClassFor).ToList();

        Assert.All(classes, c => Assert.StartsWith("chrome-", c));
        Assert.Equal(classes.Count, classes.Distinct().Count());
    }

    [Fact]
    public void EveryPaletteThemeIsClassic() =>
        Assert.All(ThemeCatalog.Themes.Where(t => t.PaletteLabel != "SIGNATURE"),
            t => Assert.Equal(ChromeStyle.Classic, t.Chrome));

    [Fact]
    public void SettingTheSameStyleRaisesNothing()
    {
        var raised = 0;
        void On() => raised++;
        ChromeHost.Changed += On;
        try
        {
            ChromeHost.Set(ChromeHost.Current);
            Assert.Equal(0, raised);
        }
        finally
        {
            ChromeHost.Changed -= On;
        }
    }
}
