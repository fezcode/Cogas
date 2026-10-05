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
        Assert.Equal("✕", BigPictureStyle.PlayStation.Accept.Glyph);
        Assert.Equal("Ⓐ", BigPictureStyle.Xbox360.Accept.Glyph);
        Assert.Equal("LB / RB", BigPictureStyle.Xbox360.Shoulders);
    }
}