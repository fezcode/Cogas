using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public sealed class SteamStoreItemTests
{
    // Trimmed from a real GetItems answer: a discounted game, a free one, an early
    // access one with no discount, and an id Steam does not know.
    const string Sample = """
    { "response": { "store_items": [
      { "id": 1174180, "success": 1, "visible": true, "name": "Red Dead Redemption 2", "appid": 1174180,
        "release": { "steam_release_date": 1575565200 },
        "best_purchase_option": { "final_price_in_cents": "1499", "original_price_in_cents": "5999",
          "formatted_final_price": "$14.99", "formatted_original_price": "$59.99", "discount_pct": 75 },
        "assets": { "asset_url_format": "steam/apps/1174180/${FILENAME}?t=1759502961", "header": "header.jpg" } },
      { "id": 570, "success": 1, "visible": true, "name": "Dota 2", "appid": 570, "is_free": true,
        "release": { "steam_release_date": 1373389200 },
        "assets": { "asset_url_format": "steam/apps/570/${FILENAME}?t=1769535998", "header": "header.jpg" } },
      { "id": 3164500, "success": 1, "visible": true, "name": "Schedule I", "appid": 3164500, "is_early_access": true,
        "release": { "steam_release_date": 1742853611, "is_early_access": true },
        "best_purchase_option": { "final_price_in_cents": "1049", "formatted_final_price": "$10.49" } },
      { "id": 1, "success": 15, "visible": false, "name": "", "appid": 0 }
    ]}}
    """;

    [Fact]
    public void ReadsNamePriceDiscountReleaseAndHeader()
    {
        var items = SteamStoreItem.Parse(Sample);
        var rdr2 = items.Single(i => i.AppId == "1174180");

        Assert.Equal("Red Dead Redemption 2", rdr2.Name);
        Assert.Equal("$14.99", rdr2.PriceText);
        Assert.Equal(75, rdr2.DiscountPercent);
        Assert.False(rdr2.IsFree);
        Assert.Equal(new DateTime(2019, 12, 5, 17, 0, 0, DateTimeKind.Utc), rdr2.ReleaseUtc);
        Assert.Equal(
            "https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/1174180/header.jpg?t=1759502961",
            rdr2.HeaderImage);
    }

    [Fact]
    public void AFreeGameSaysFreeEvenWithoutAPurchaseOption()
    {
        var dota = SteamStoreItem.Parse(Sample).Single(i => i.AppId == "570");
        Assert.True(dota.IsFree);
        Assert.Equal("Free", dota.PriceText);
        Assert.Equal(0, dota.DiscountPercent);
    }

    [Fact]
    public void NoDiscountFieldMeansNoDiscount()
    {
        var ea = SteamStoreItem.Parse(Sample).Single(i => i.AppId == "3164500");
        Assert.Equal("$10.49", ea.PriceText);
        Assert.Equal(0, ea.DiscountPercent);
        Assert.Null(ea.HeaderImage);
    }

    [Fact]
    public void AnIdSteamDoesNotKnowIsLeftOut()
    {
        var items = SteamStoreItem.Parse(Sample);
        Assert.Equal(3, items.Count);
        Assert.DoesNotContain(items, i => i.AppId == "0" || i.AppId == "1");
    }

    [Fact]
    public void ComingSoonIsFlaggedAndHasNoDate()
    {
        var json = """
        { "response": { "store_items": [
          { "id": 42, "success": 1, "name": "Someday", "appid": 42,
            "release": { "steam_release_date": 0, "is_coming_soon": true, "custom_release_date_message": "2027" } }
        ]}}
        """;
        var item = SteamStoreItem.Parse(json).Single();
        Assert.True(item.IsComingSoon);
        Assert.Null(item.ReleaseUtc);
        Assert.Equal("", item.PriceText);
    }

    [Fact]
    public void EmptyOrMalformedResponsesYieldEmptyLists()
    {
        Assert.Empty(SteamStoreItem.Parse("{}"));
        Assert.Empty(SteamStoreItem.Parse("""{"response": {}}"""));
        Assert.Empty(SteamStoreItem.Parse("""{"response": {"store_items": "nope"}}"""));
    }
}
