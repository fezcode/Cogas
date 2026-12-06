using Avalonia.Media;
using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class FinderPaletteTests
{
    // The two tables are Binder's, value for value (Binder.Core/Settings/ThemePalette.cs).
    [Fact]
    public void TheTablesAreBinders()
    {
        Assert.Equal(37, FinderPalette.Dark.Count);
        Assert.Equal(FinderPalette.Dark.Keys.OrderBy(k => k), FinderPalette.Light.Keys.OrderBy(k => k));

        Assert.Equal("#1C1C1E", FinderPalette.Dark["WindowBackground"]);
        Assert.Equal("#2A2A2D", FinderPalette.Dark["SidebarBackground"]);
        Assert.Equal("#3A3A3C", FinderPalette.Dark["SidebarSelected"]);
        Assert.Equal("#2C2C2E", FinderPalette.Dark["PillBackground"]);
        Assert.Equal("#EBEBF0", FinderPalette.Dark["PrimaryText"]);
        Assert.Equal("#98989F", FinderPalette.Dark["SecondaryText"]);
        Assert.Equal("#73000000", FinderPalette.Dark["PrefsScrim"]);

        Assert.Equal("#F6F6F7", FinderPalette.Light["WindowBackground"]);
        Assert.Equal("#E6E6E9", FinderPalette.Light["SidebarBackground"]);
        Assert.Equal("#D5D5DA", FinderPalette.Light["PillBorder"]);
        Assert.Equal("#1D1D1F", FinderPalette.Light["PrimaryText"]);
        Assert.Equal("#248A3D", FinderPalette.Light["CloudSynced"]);
    }

    [Theory]
    [InlineData("#B8327A", "#FFFFFF")]
    [InlineData("#0A84FF", "#FFFFFF")]
    [InlineData("#8E8E93", "#FFFFFF")]
    [InlineData("#FFF59D", "#1D1D1F")]
    [InlineData("nonsense", "#FFFFFF")]
    public void TextOnAnAccentIsWhiteUnlessTheAccentIsPale(string accent, string expected) =>
        Assert.Equal(expected, FinderPalette.TextOn(accent));

    [Fact]
    public void DefaultsAreBinders()
    {
        var a = new FinderAppearance();

        Assert.Equal(FinderThemeChoice.Dark, a.Theme);
        Assert.Equal("#B8327A", a.Accent);
        Assert.Equal(0.14, a.WindowTransparency);
        Assert.Equal(0.28, a.SidebarTransparency);
        Assert.False(a.ReduceTransparency);
        Assert.Equal(WindowButtonsPlacement.Left, a.WindowButtons);
    }

    [Fact]
    public void TransparencySetsHowMuchOfTheWindowAndSidebarIsPainted()
    {
        var c = FinderPalette.Colors(new FinderAppearance(), systemIsDark: true);

        Assert.Equal((byte)Math.Round(0.86 * 255), c["Finder.WindowBrush"].A);
        Assert.Equal((byte)Math.Round(0.72 * 255), c["Finder.SidebarBrush"].A);
        Assert.Equal(Color.Parse("#B8327A"), c["Finder.AccentBrush"]);
        Assert.Equal(Color.Parse("#2C2C2E"), c["Finder.PillBackground"]);
    }

    [Fact]
    public void ReduceTransparencyPaintsBothOpaque()
    {
        var c = FinderPalette.Colors(new FinderAppearance { ReduceTransparency = true }, systemIsDark: true);

        Assert.Equal(255, c["Finder.WindowBrush"].A);
        Assert.Equal(255, c["Finder.SidebarBrush"].A);
    }

    [Fact]
    public void AutoFollowsTheSystem()
    {
        var auto = new FinderAppearance { Theme = FinderThemeChoice.Auto };

        Assert.Equal(Color.Parse("#EBEBF0"), FinderPalette.Colors(auto, systemIsDark: true)["Finder.PrimaryText"]);
        Assert.Equal(Color.Parse("#1D1D1F"), FinderPalette.Colors(auto, systemIsDark: false)["Finder.PrimaryText"]);
        Assert.False(FinderPalette.Definition(auto, systemIsDark: false).IsDark);
        Assert.True(FinderPalette.Definition(auto, systemIsDark: true).IsDark);
    }

    [Fact]
    public void TheDefinitionMapsCogasTokensOntoBinders()
    {
        var a = new FinderAppearance();
        var t = ThemeTokens.Brushes(FinderPalette.Definition(a, systemIsDark: true));

        Assert.Equal(0, t["Bg0"].A);
        Assert.Equal(0, t["BgTopBar"].A);
        Assert.Equal(Color.Parse("#2C2C2E"), t["BgElevated"]);
        Assert.Equal(Color.Parse("#2C2C2E"), t["Surface"]);
        Assert.Equal(Color.Parse("#38383B"), t["SurfaceHover"]);
        Assert.Equal(Color.Parse("#3A3A3D"), t["Line"]);
        Assert.Equal(Color.Parse("#333336"), t["LineSubtle"]);
        Assert.Equal(Color.Parse("#EBEBF0"), t["Text"]);
        Assert.Equal(Color.Parse("#98989F"), t["Muted"]);
        Assert.Equal(Color.Parse("#B8327A"), t["Accent"]);
        Assert.Equal(Color.Parse("#FFFFFF"), t["OnAccent"]);
        Assert.Equal(Color.Parse("#30D158"), t["Green"]);
        Assert.Equal(Color.Parse("#EBEBF0"), t["SidebarText"]);
    }

    [Fact]
    public void AnAppearanceSurvivesASaveAndReload()
    {
        var store = new Dictionary<string, string?>();
        var a = new FinderAppearance
        {
            Theme = FinderThemeChoice.Light, Accent = "#0A84FF", WindowTransparency = 0.3,
            SidebarTransparency = 0.5, ReduceTransparency = true, WindowButtons = WindowButtonsPlacement.Windows,
        };

        a.Save((k, v) => store[k] = v);
        var b = FinderAppearance.Load(k => store.TryGetValue(k, out var v) ? v : null);

        Assert.True(a.Same(b));
        Assert.Equal(new[]
        {
            "finder_accent", "finder_reduce_transparency", "finder_sidebar_transparency",
            "finder_theme", "finder_window_buttons", "finder_window_transparency",
        }, store.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void GarbageTakesTheDefaults()
    {
        var a = FinderAppearance.Load(k => k switch
        {
            "finder_theme" => "Sepia", "finder_accent" => "pink!", "finder_window_transparency" => "12",
            _ => null,
        });

        Assert.Equal(FinderThemeChoice.Dark, a.Theme);
        Assert.Equal("#B8327A", a.Accent);
        Assert.Equal(1, a.WindowTransparency);
    }

    [Fact]
    public void TheCatalogCarriesBinderFinder()
    {
        var finder = ThemeCatalog.FindTheme("binder-finder");

        Assert.Equal("binder-finder", finder.Key);
        Assert.Equal(ChromeStyle.Finder, finder.Chrome);
    }
}
