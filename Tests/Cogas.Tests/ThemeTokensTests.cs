using Avalonia;
using Avalonia.Media;
using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class ThemeTokensTests
{
    static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Cogas.csproj")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Cogas.csproj not found above the test folder");
    }

    [Fact]
    public void EveryThemeProducesEveryKey()
    {
        var expected = ThemeTokens.Brushes(ThemeCatalog.Themes[0]).Keys.OrderBy(k => k).ToArray();

        foreach (var theme in ThemeCatalog.Themes)
            Assert.Equal(expected, ThemeTokens.Brushes(theme).Keys.OrderBy(k => k).ToArray());
    }

    [Fact]
    public void SidebarInkDefaultsToTheLiteralsItReplaces()
    {
        var b = ThemeTokens.Brushes(ThemeCatalog.FindTheme("default"));

        Assert.Equal(Color.Parse("#FFFFFF"), b["SidebarStrong"]);
        Assert.Equal(Color.Parse("#D0E3DA"), b["SidebarText"]);
        Assert.Equal(Color.Parse("#A8BBB1"), b["SidebarSoft"]);
        Assert.Equal(Color.Parse("#7F9489"), b["SidebarMuted"]);
        Assert.Equal(Color.Parse("#8FA89B"), b["SidebarSubtle"]);
        Assert.Equal(Color.Parse("#5F7268"), b["SidebarDim"]);
        Assert.Equal(Color.Parse("#1AFFFFFF"), b["SidebarWash"]);
        Assert.Equal(Color.Parse("#26FFFFFF"), b["SidebarWashStrong"]);
        Assert.Equal(Color.Parse("#80FFFFFF"), b["SidebarFaint"]);
    }

    [Fact]
    public void AThemeCanNameItsOwnSidebarInk()
    {
        var theme = ThemeCatalog.FindTheme("default") with { SidebarText = "#112233" };

        Assert.Equal(Color.Parse("#112233"), ThemeTokens.Brushes(theme)["SidebarText"]);
    }

    [Fact]
    public void ExistingTokensAreUnchanged()
    {
        var light = ThemeTokens.Brushes(ThemeCatalog.FindTheme("default"));
        var dark = ThemeTokens.Brushes(ThemeCatalog.FindTheme("harbor-night"));

        Assert.Equal(Color.Parse("#183327"), light["Accent"]);
        Assert.Equal(Color.Parse("#183327"), light["AccentActive"]);
        Assert.Equal(Color.Parse("#D97706"), light["SidebarAccent"]);
        Assert.Equal((byte)(0.15 * 255), light["AccentMuted"].A);
        Assert.Equal((byte)(0.85 * 255), light["CyanHover"].A);
        Assert.Equal((byte)(0.08 * 255), light["SidebarHover"].A);
        Assert.Equal((byte)(0.10 * 255), dark["SidebarHover"].A);
        Assert.Equal(Color.FromArgb((byte)(0.25 * 255), 0, 0, 0), light["SidebarBorder"]);
        Assert.Equal(Color.FromArgb((byte)(0.08 * 255), 255, 255, 255), dark["SidebarBorder"]);
        Assert.Equal(light["Text"], light["TextControlForeground"]);
        Assert.Equal(light["Muted"], light["TextControlPlaceholderForeground"]);
        Assert.Equal(light["Surface"], light["ComboBoxBackground"]);
        Assert.Equal(light["BgElevated"], light["ComboBoxDropDownBackground"]);
        Assert.Equal(light["Cyan"], light["TextControlBorderBrushFocused"]);
    }

    [Fact]
    public void BlueprintKeepsItsWhiteSidebarAccent() =>
        Assert.Equal(Color.Parse("#FFFFFF"),
            ThemeTokens.Brushes(ThemeCatalog.FindTheme("blueprint"))["SidebarAccent"]);

    [Theory]
    [InlineData("Views/MainWindow.axaml")]
    [InlineData("App.axaml")]
    public void SidebarInkLiteralsAreGone(string relativePath)
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot(), relativePath));

        // Each default may appear once: where App.axaml declares the token itself.
        foreach (var literal in new[] { "#D0E3DA", "#7F9489", "#A8BBB1", "#5F7268", "#8FA89B" })
        {
            var uses = text.Split(literal, StringSplitOptions.None).Length - 1;
            var allowed = relativePath == "App.axaml" ? 1 : 0;
            Assert.True(uses <= allowed, $"{literal} appears {uses} time(s) in {relativePath}");
        }
    }

    [Fact]
    public void ClassicShapeMatchesTodaysLiterals()
    {
        var s = ThemeTokens.Shape(ChromeStyle.Classic);

        Assert.Equal(new CornerRadius(6), s["RadiusControl"]);
        Assert.Equal(new CornerRadius(8), s["RadiusRow"]);
        Assert.Equal(new CornerRadius(10), s["RadiusTile"]);
        Assert.Equal(new CornerRadius(12), s["RadiusCard"]);
        Assert.Equal(new CornerRadius(14), s["RadiusHero"]);
        Assert.Equal(new CornerRadius(16), s["RadiusFrame"]);
        Assert.Equal(new CornerRadius(15, 15, 0, 0), s["RadiusFrameTop"]);
        Assert.Equal(new CornerRadius(0, 0, 15, 15), s["RadiusFrameBottom"]);
        Assert.Equal(BoxShadows.Parse("0 4 24 #33000000"), s["ShadowFrame"]);
        Assert.Equal(BoxShadows.Parse("0 16 48 #66000000"), s["ShadowOverlay"]);
        Assert.Equal(BoxShadows.Parse("0 24 64 #80000000"), s["ShadowOverlayStrong"]);
        Assert.Equal(new Thickness(14, 8), s["PadControl"]);
        Assert.Equal(new Thickness(20), s["PadCard"]);
    }

    [Fact]
    public void EveryChromeStyleDefinesTheSameShapeKeys()
    {
        var expected = ThemeTokens.Shape(ChromeStyle.Classic).Keys.OrderBy(k => k).ToArray();

        foreach (var style in Enum.GetValues<ChromeStyle>())
            Assert.Equal(expected, ThemeTokens.Shape(style).Keys.OrderBy(k => k).ToArray());
    }

    [Fact]
    public void GlassCastsNoShadows()
    {
        var s = ThemeTokens.Shape(ChromeStyle.Glass);

        Assert.Equal(0, ((BoxShadows)s["ShadowFrame"]).Count);
        Assert.Equal(0, ((BoxShadows)s["ShadowOverlay"]).Count);
        Assert.Equal(0, ((BoxShadows)s["ShadowOverlayStrong"]).Count);
    }

    [Theory]
    [InlineData("RadiusControl")]
    [InlineData("RadiusFrame")]
    [InlineData("ShadowFrame")]
    [InlineData("PadControl")]
    public void AppDeclaresEachShapeTokenSoTheWindowIsRightBeforeBoot(string key) =>
        Assert.Contains($"x:Key=\"{key}\"", File.ReadAllText(Path.Combine(RepoRoot(), "App.axaml")));
}

public class SolidBackgroundTests
{
    // Things that must hide what is behind them (the startup overlay, ink on an
    // accent fill) cannot use Bg0, which the glass and Binder leave clear.
    [Fact]
    public void EveryThemeHasAnOpaqueBackground()
    {
        foreach (var theme in ThemeCatalog.Themes)
            Assert.Equal(255, ThemeTokens.Brushes(theme)["BgSolid"].A);
    }

    [Fact]
    public void ForAPaletteItIsThePageColour()
    {
        var b = ThemeTokens.Brushes(ThemeCatalog.FindTheme("default"));

        Assert.Equal(b["Bg0"], b["BgSolid"]);
    }
}
