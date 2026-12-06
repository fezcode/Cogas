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

public class GlassAppearanceStoreTests
{
    [Fact]
    public void AnAppearanceSurvivesASaveAndReload()
    {
        var store = new Dictionary<string, string?>();
        var a = new GlassAppearance
        {
            Material = BackdropMaterial.Acrylic, Tint = "#6CC3F2",
            Glassiness = 0.25, Transparency = 0.8, ColorLevel = 0.1,
        };

        a.Save((k, v) => store[k] = v);
        var b = GlassAppearance.Load(k => store.TryGetValue(k, out var v) ? v : null);

        Assert.Equal(BackdropMaterial.Acrylic, b.Material);
        Assert.Equal("#6CC3F2", b.Tint);
        Assert.Equal(0.25, b.Glassiness);
        Assert.Equal(0.8, b.Transparency);
        Assert.Equal(0.1, b.ColorLevel);
        Assert.Equal(new[]
        {
            "glass_color_level", "glass_glassiness", "glass_material", "glass_tint", "glass_transparency",
        }, store.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void NothingSavedGivesAteliersDefaults()
    {
        var a = GlassAppearance.Load(_ => null);

        Assert.Equal(BackdropMaterial.Mica, a.Material);
        Assert.Equal(0.6, a.Glassiness);
        Assert.Equal(0.55, a.Transparency);
        Assert.Equal(0.5, a.ColorLevel);
        Assert.Equal("#8B6CF0", a.Tint);
    }

    [Fact]
    public void GarbageIsClampedNotTrusted()
    {
        var a = GlassAppearance.Load(k => k switch
        {
            "glass_material" => "Plasma",
            "glass_glassiness" => "900",
            "glass_transparency" => "abc",
            "glass_tint" => "zzz",
            _ => null,
        });

        Assert.Equal(BackdropMaterial.Mica, a.Material);
        Assert.Equal(1, a.Glassiness);
        Assert.Equal(0.55, a.Transparency);
        Assert.Equal("#8B6CF0", a.Tint);
    }

    [Fact]
    public void NumbersAreWrittenTheSameInEveryLocale()
    {
        var store = new Dictionary<string, string?>();
        var was = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
        try { new GlassAppearance { Glassiness = 0.25 }.Save((k, v) => store[k] = v); }
        finally { System.Globalization.CultureInfo.CurrentCulture = was; }

        Assert.Equal("0.25", store["glass_glassiness"]);
    }

    [Fact]
    public void TurningTheHueKeepsAColourfulTintsStrength()
    {
        var turned = GlassPalette.WithHue(Color.Parse("#8B6CF0"), 200).ToHsv();
        var before = Color.Parse("#8B6CF0").ToHsv();

        Assert.Equal(200, turned.H, 0);
        Assert.Equal(before.S, turned.S, 2);
        Assert.Equal(before.V, turned.V, 2);
    }

    [Fact]
    public void AGreyTintIsGivenColourToTurn()
    {
        var turned = GlassPalette.WithHue(Color.Parse("#404040"), 120).ToHsv();

        Assert.Equal(0.55, turned.S, 2);
        Assert.Equal(0.94, turned.V, 2);
    }
}
