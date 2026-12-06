using Avalonia.Media;
using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class GlassPaletteTests
{
    // The reference values are what Atelier's own maths give for its default
    // appearance, not the placeholder brushes in its App.axaml.
    [Fact]
    public void DefaultAppearanceGivesAteliersColours()
    {
        var c = GlassPalette.Colors(new GlassAppearance());

        Assert.Equal(Color.Parse("#96221B38"), c["Atelier.BackdropBrush"]);
        Assert.Equal(Color.Parse("#AB95F4"), c["Atelier.AccentBrush"]);
        Assert.Equal(Color.Parse("#6F56BF"), c["Atelier.AccentSolidBrush"]);
        Assert.Equal(Color.Parse("#F5F2FF"), c["Atelier.TextBrush"]);
        Assert.Equal(Color.Parse("#FF8FA3"), c["Atelier.DangerBrush"]);
    }

    [Fact]
    public void SolidMaterialLetsNothingThrough()
    {
        var c = GlassPalette.Colors(new GlassAppearance { Material = BackdropMaterial.Solid, Transparency = 1 });

        Assert.Equal(255, c["Atelier.BackdropBrush"].A);
    }

    [Fact]
    public void NormalisedClampsAHandEditedAppearance()
    {
        var a = new GlassAppearance
        {
            Glassiness = 7, Transparency = -3, ColorLevel = double.NaN,
            Tint = "not a colour", Material = (BackdropMaterial)42,
        }.Normalised();

        Assert.Equal(1, a.Glassiness);
        Assert.Equal(0, a.Transparency);
        Assert.Equal(0.5, a.ColorLevel);
        Assert.Equal(GlassPalette.DefaultTint, a.Tint);
        Assert.Equal(BackdropMaterial.Mica, a.Material);
    }

    [Fact]
    public void TheDefinitionMapsCogasTokensOntoTheGlass()
    {
        var a = new GlassAppearance();
        var c = GlassPalette.Colors(a);
        var t = ThemeTokens.Brushes(GlassPalette.Definition(a));

        Assert.Equal(0, t["Bg0"].A);
        Assert.Equal(c["Atelier.ChromeBrush"], t["BgTopBar"]);
        Assert.Equal(c["Atelier.PaneBrush"], t["BgSidebar"]);
        Assert.Equal(c["Atelier.PopupBrush"], t["BgElevated"]);
        Assert.Equal(c["Atelier.CardBrush"], t["Surface"]);
        Assert.Equal(c["Atelier.CardHoverBrush"], t["SurfaceHover"]);
        Assert.Equal(c["Atelier.CardPressedBrush"], t["SurfaceActive"]);
        Assert.Equal(c["Atelier.StrokeBrush"], t["Line"]);
        Assert.Equal(c["Atelier.StrokeStrongBrush"], t["LineBright"]);
        Assert.Equal(c["Atelier.DividerBrush"], t["LineSubtle"]);
        Assert.Equal(c["Atelier.TextBrush"], t["Text"]);
        Assert.Equal(c["Atelier.TextMutedBrush"], t["Muted"]);
        Assert.Equal(c["Atelier.TextFaintBrush"], t["Dim"]);
        Assert.Equal(c["Atelier.AccentSolidBrush"], t["Accent"]);
        Assert.Equal(c["Atelier.AccentSolidHoverBrush"], t["AccentHover"]);
        Assert.Equal(c["Atelier.AccentBrush"], t["Cyan"]);
        Assert.Equal(c["Atelier.DangerBrush"], t["Red"]);
        Assert.Equal(c["Atelier.SuccessBrush"], t["Green"]);
        Assert.Equal(c["Atelier.WarmBrush"], t["Gold"]);
    }

    [Fact]
    public void TheCatalogCarriesAtelierGlass()
    {
        var glass = ThemeCatalog.FindTheme("atelier-glass");

        Assert.Equal("atelier-glass", glass.Key);
        Assert.Equal(ChromeStyle.Glass, glass.Chrome);
        Assert.True(glass.IsDark);
    }
}
