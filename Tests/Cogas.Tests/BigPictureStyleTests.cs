using Cogas.Views;
using Xunit;

namespace Cogas.Tests;

public class BigPictureStyleTests
{
    [Theory]
    // "xbox" was saved by the Series look the 360 replaced; it now means the 360.
    [InlineData("xbox", "xbox")]
    [InlineData("XBOX", "xbox")]
    [InlineData("playstation", "playstation")]
    [InlineData(null, "playstation")]
    [InlineData("", "playstation")]
    [InlineData("nintendo", "playstation")]
    public void Find_FallsBackToPlayStation(string? saved, string expected) =>
        Assert.Equal(expected, BigPictureStyle.Find(saved).Key);

    [Fact]
    public void TheTwoLooksDiffer_WhereTheyShould()
    {
        Assert.Equal(BigPictureLayout.Tiles, BigPictureStyle.PlayStation.Layout);
        Assert.Equal(BigPictureLayout.Blades, BigPictureStyle.Xbox360.Layout);
        Assert.Equal("Shelves", BigPictureStyle.PlayStation.ShelvesWord);
        Assert.Equal("Blades", BigPictureStyle.Xbox360.ShelvesWord);
    }
}

public class ControllerSchemeTests
{
    [Theory]
    [InlineData(null, "xbox")]
    [InlineData("", "xbox")]
    [InlineData("xbox", "xbox")]
    [InlineData("PLAYSTATION", "playstation")]
    [InlineData("gamecube", "xbox")]
    public void Find_DefaultsToXbox(string? saved, string expected) =>
        Assert.Equal(expected, ControllerScheme.Find(saved).Key);

    [Fact]
    public void EachSchemeNamesItsOwnButtons()
    {
        Assert.Equal("Ⓐ", ControllerScheme.Xbox.Accept.Glyph);
        Assert.Equal("Ⓑ", ControllerScheme.Xbox.Back.Glyph);
        Assert.Equal("LB / RB", ControllerScheme.Xbox.Shoulders);
        Assert.Equal("✕", ControllerScheme.PlayStation.Accept.Glyph);
        Assert.Equal("L1 / R1", ControllerScheme.PlayStation.Shoulders);
    }
}
