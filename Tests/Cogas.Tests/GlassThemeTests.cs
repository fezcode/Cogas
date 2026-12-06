using Avalonia.Controls;
using Avalonia.Media;
using Cogas.Models;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class GlassThemeTests
{
    [Fact]
    public void LeavingGlassLeavesNoKeyBehindAndKeepsWhatWasThere()
    {
        var r = new ResourceDictionary
        {
            ["TextControlBackground"] = new SolidColorBrush(Colors.Red),
            ["Unrelated"] = 1,
        };
        var before = r.Keys.Cast<object>().Select(k => k.ToString()).OrderBy(k => k).ToArray();

        GlassTheme.Write(r, new GlassAppearance());
        Assert.True(r.ContainsKey("Atelier.BackdropBrush"));
        Assert.True(r.ContainsKey("ButtonBackground"));
        Assert.True(r.ContainsKey("ToolTipBackground"));

        GlassTheme.Clear(r);

        Assert.Equal(before, r.Keys.Cast<object>().Select(k => k.ToString()).OrderBy(k => k).ToArray());
    }

    [Fact]
    public void WritingTwiceStillClearsEverything()
    {
        var r = new ResourceDictionary();

        GlassTheme.Write(r, new GlassAppearance());
        GlassTheme.Write(r, new GlassAppearance { Tint = "#6CC3F2" });
        GlassTheme.Clear(r);

        Assert.Empty(r.Keys);
    }

    [Fact]
    public void TheBrushesCarryThePalettesColours()
    {
        var r = new ResourceDictionary();
        var a = new GlassAppearance();

        GlassTheme.Write(r, a);

        Assert.Equal(GlassPalette.Colors(a)["Atelier.BackdropBrush"],
            ((ISolidColorBrush)r["Atelier.BackdropBrush"]!).Color);
        Assert.IsAssignableFrom<IGradientBrush>(r["Atelier.SheenBrush"]);
        Assert.IsAssignableFrom<IGradientBrush>(r["Atelier.RimBrush"]);
        Assert.Same(r["Atelier.PopupBrush"], r["ToolTipBackground"]);
        GlassTheme.Clear(r);
    }
}
