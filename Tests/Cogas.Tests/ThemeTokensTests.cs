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
}
