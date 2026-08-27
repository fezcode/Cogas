using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class SteamFeaturedTests
{
    const string Sample = """
    {
      "specials": { "id": "cat_specials", "name": "Specials", "items": [
        { "id": 620, "type": 0, "name": "Portal 2", "discounted": true,
          "discount_percent": 90, "original_price": 1999, "final_price": 199,
          "currency": "USD", "small_capsule_image": "https://cdn/small620.jpg",
          "large_capsule_image": "https://cdn/large620.jpg" }
      ]},
      "top_sellers": { "id": "cat_topsellers", "name": "Top Sellers", "items": [
        { "id": 570, "type": 0, "name": "Dota 2", "discounted": false,
          "discount_percent": 0, "original_price": null, "final_price": null,
          "currency": "USD", "large_capsule_image": "https://cdn/large570.jpg" }
      ]},
      "new_releases": { "id": "cat_newreleases", "name": "New Releases", "items": [] }
    }
    """;

    [Fact]
    public void ParsesAllThreeShelves()
    {
        var f = SteamFeatured.Parse(Sample);
        Assert.True(f.Any);
        Assert.Single(f.Specials);
        Assert.Single(f.TopSellers);
        Assert.Empty(f.NewReleases);
    }

    [Fact]
    public void PricesArriveInMinorUnitsAndLeaveInMajor()
    {
        var deal = SteamFeatured.Parse(Sample).Specials[0];
        Assert.Equal("620", deal.AppId);
        Assert.Equal(1.99m, deal.Price);
        Assert.Equal(19.99m, deal.OriginalPrice);
        Assert.Equal(90, deal.DiscountPercent);
    }

    [Fact]
    public void UnpricedItemStaysUnpricedNotFree()
    {
        var item = SteamFeatured.Parse(Sample).TopSellers[0];
        Assert.Null(item.Price);
        Assert.Null(item.OriginalPrice);
        Assert.Equal(0, item.DiscountPercent);
    }

    [Fact]
    public void SmallCapsuleWinsOverLarge()
    {
        // The strip renders small tiles, so the small capsule is the right fetch;
        // the large one is only the fallback.
        Assert.Equal("https://cdn/small620.jpg", SteamFeatured.Parse(Sample).Specials[0].Capsule);
        Assert.Equal("https://cdn/large570.jpg", SteamFeatured.Parse(Sample).TopSellers[0].Capsule);
    }

    [Fact]
    public void MalformedPayloadYieldsEmptyNotThrow()
    {
        Assert.False(SteamFeatured.Parse("{}").Any);
        Assert.False(SteamFeatured.Parse("""{"specials": {"items": "nope"}}""").Any);
    }
}
