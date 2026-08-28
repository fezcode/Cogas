using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public sealed class CoverRefTests
{
    [Fact]
    public void MakeAndParseRoundTrip()
    {
        var reference = CoverRef.Make(42);
        Assert.Equal("cogas-cover://42", reference);
        Assert.True(CoverRef.Is(reference));
        Assert.True(CoverRef.TryParse(reference, out var id));
        Assert.Equal(42, id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\covers\art.png")]
    [InlineData("https://cdn.example/art.jpg")]
    [InlineData("cogas-cover://")]
    [InlineData("cogas-cover://zero")]
    [InlineData("cogas-cover://0")]
    [InlineData("cogas-cover://-3")]
    [InlineData("COGAS-COVER://42")]
    public void AnythingElseIsNotAReference(string? value) =>
        Assert.False(CoverRef.TryParse(value, out _));

    [Fact]
    public void AFilePathAndAUrlAreNotReferences()
    {
        Assert.False(CoverRef.Is(@"C:\covers\art.png"));
        Assert.False(CoverRef.Is("https://cdn.example/art.jpg"));
        Assert.False(CoverRef.Is(null));
    }
}
