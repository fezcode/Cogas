using Cogas.Models;
using Cogas.Views;
using Xunit;

namespace Cogas.Tests;

public class XmbPaletteTests
{
    [Fact]
    public void Daylight_PeaksAtNoon_AndIsDeepestAtMidnight()
    {
        Assert.Equal(1.0, XmbPalette.Daylight(TimeSpan.FromHours(12)), 6);
        Assert.Equal(0.35, XmbPalette.Daylight(TimeSpan.Zero), 6);
        Assert.True(XmbPalette.Daylight(TimeSpan.FromHours(9)) > XmbPalette.Daylight(TimeSpan.FromHours(6)));
        Assert.True(XmbPalette.Daylight(TimeSpan.FromHours(18)) > XmbPalette.Daylight(TimeSpan.FromHours(22)));
    }

    [Fact]
    public void EachMonthHasItsOwnColour()
    {
        var colours = Enumerable.Range(1, 12).Select(XmbPalette.MonthColour).ToHashSet();
        Assert.Equal(12, colours.Count);
        Assert.Equal(XmbPalette.MonthColour(12), new Rgb(0xC8, 0x2E, 0x2E)); // December is red
    }

    [Fact]
    public void Gradient_RunsDarkerToTheBottom_AndDarkerAtNight()
    {
        var noon = XmbPalette.For(new DateTime(2026, 10, 3, 12, 0, 0));
        var night = XmbPalette.For(new DateTime(2026, 10, 3, 1, 0, 0));
        Assert.True(noon.Bottom.R + noon.Bottom.G + noon.Bottom.B < noon.Top.R + noon.Top.G + noon.Top.B);
        Assert.True(night.Top.R + night.Top.G + night.Top.B < noon.Top.R + noon.Top.G + noon.Top.B);
    }
}

public class PlayStation3StyleTests
{
    [Fact]
    public void Ps3_IsTheCrossBar_WithPlayStationButtons()
    {
        var ps3 = BigPictureStyle.Find("ps3");
        Assert.Same(BigPictureStyle.PlayStation3, ps3);
        Assert.Equal(BigPictureLayout.CrossBar, ps3.Layout);
        Assert.Equal("✕", ps3.Accept.Glyph);
        Assert.Equal(3, BigPictureStyle.All.Select(s => s.Key).Distinct().Count());
    }

    [Fact]
    public void SteamArt_OffersAHeader_LocalFirst()
    {
        using var c = new FakeLibraryCache();
        var header = c.Touch("570", "a157aa8d", "library_header.jpg");
        Assert.Equal(header, SteamArt.Resolve(c.Root, "570").Header);
        Assert.Equal(SteamArt.HeaderUrl("620"), SteamArt.Resolve(c.Root, "620").Header);
    }
}