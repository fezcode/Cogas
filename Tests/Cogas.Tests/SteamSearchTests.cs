using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class SteamSearchTests
{
    const string Json = """
        {"total":3,"items":[
            {"type":"app","name":"Portal 2","id":620,
             "price":{"currency":"USD","initial":579,"final":579},
             "tiny_image":"https://cdn/620/capsule.jpg","metascore":"95"},
            {"type":"app","name":"Bridge Constructor Portal","id":684410,
             "price":{"currency":"USD","initial":579,"final":57},
             "tiny_image":"https://cdn/684410/capsule.jpg","metascore":""},
            {"type":"bundle","name":"Portal Bundle","id":999,
             "tiny_image":"https://cdn/999/capsule.jpg"}
        ]}
        """;

    [Fact]
    public void ParsesAppRows()
    {
        var r = SteamSearchResult.Parse(Json);

        Assert.Equal(2, r.Count);
        Assert.Equal("620", r[0].AppId);
        Assert.Equal("Portal 2", r[0].Name);
        Assert.Equal("https://cdn/620/capsule.jpg", r[0].Thumbnail);
        Assert.Equal(95, r[0].Metascore);
    }

    [Fact]
    public void SkipsBundlesAndSubscriptions()
    {
        // appdetails will not answer for a bundle id, so a row we cannot open is noise.
        Assert.DoesNotContain(SteamSearchResult.Parse(Json), x => x.Name == "Portal Bundle");
    }

    [Fact]
    public void PriceIsConvertedFromMinorUnits() =>
        Assert.Equal(5.79m, SteamSearchResult.Parse(Json)[0].Price);

    [Fact]
    public void DiscountIsDerivedFromInitialAndFinal()
    {
        // The search endpoint sends no discount_percent, unlike appdetails.
        var discounted = SteamSearchResult.Parse(Json)[1];

        Assert.Equal(0.57m, discounted.Price);
        Assert.Equal(90, discounted.DiscountPercent);
    }

    [Fact]
    public void UndiscountedRowsReportZero() =>
        Assert.Equal(0, SteamSearchResult.Parse(Json)[0].DiscountPercent);

    [Fact]
    public void EmptyMetascoreIsNull() =>
        Assert.Null(SteamSearchResult.Parse(Json)[1].Metascore);

    [Theory]
    [InlineData("""{"total":0,"items":[]}""")]
    [InlineData("{}")]
    public void EmptyResponsesGiveNoRows(string json) =>
        Assert.Empty(SteamSearchResult.Parse(json));

    [Fact]
    public void RowsWithoutAPriceStillParse()
    {
        const string free = """{"items":[{"type":"app","name":"Free Game","id":1}]}""";
        var r = SteamSearchResult.Parse(free).Single();

        Assert.Null(r.Price);
        Assert.Equal("1", r.AppId);
    }
}
