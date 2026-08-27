using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class SteamTagsTests
{
    [Fact]
    public void ParsesThePopularTagList()
    {
        var tags = SteamTag.ParsePopular(
            """[{"tagid":492,"name":"Indie"},{"tagid":19,"name":"Action"},{"tagid":0,"name":""}]""");

        Assert.Equal(2, tags.Count);
        Assert.Equal(new SteamTag(492, "Indie"), tags[0]);
        Assert.Equal(new SteamTag(19, "Action"), tags[1]);
    }

    [Fact]
    public void AppTagIdsKeepTheirWeightOrder()
    {
        // GetItems sends tagids strongest-first; that order is the display order.
        var json = """
        {"response":{"store_items":[{"appid":620,"tagids":[4182,1625,19],
          "tags":[{"tagid":4182,"weight":603}]}]}}
        """;

        Assert.Equal(new[] { 4182, 1625, 19 }, SteamTag.ParseAppTagIds(json));
    }

    [Fact]
    public void MalformedPayloadsYieldEmptyNotThrow()
    {
        Assert.Empty(SteamTag.ParsePopular("{}"));
        Assert.Empty(SteamTag.ParseAppTagIds("{}"));
        Assert.Empty(SteamTagSearch.Parse("{}").Rows);
    }
}

public class SteamTagSearchTests
{
    // Trimmed from a real infinite-search response; the parser leans only on the
    // data attributes and class names Steam's own scripts depend on.
    const string Sample = """
    {"success":1,"results_html":"<a href=\"https://store.steampowered.com/app/730/CS2/\"\n data-ds-appid=\"730\" class=\"search_result_row\">\n<div class=\"search_capsule\"><img src=\"https://cdn/730/capsule_231x87.jpg\" ></div>\n<span class=\"title\">Counter-Strike 2</span>\n<div class=\"search_price_discount_combined\" data-price-final=\"0\"><div class=\"discount_block no_discount\"><div class=\"discount_prices\"><div class=\"discount_final_price free\">Free</div></div></div></div>\n</a>\n<a href=\"https://store.steampowered.com/app/620/Portal_2/\"\n data-ds-appid=\"620\" class=\"search_result_row\">\n<div class=\"search_capsule\"><img src=\"https://cdn/620/capsule_231x87.jpg\" ></div>\n<span class=\"title\">Portal 2 &amp; Friends</span>\n<div class=\"search_price_discount_combined\" data-price-final=\"199\"><div class=\"discount_block search_discount_block\"><div class=\"discount_pct\">-90%</div><div class=\"discount_prices\"><div class=\"discount_original_price\">$19.99</div><div class=\"discount_final_price\">$1.99</div></div></div></div>\n</a>","total_count":14220}
    """;

    [Fact]
    public void ParsesRowsWithPriceAndDiscount()
    {
        var (rows, total) = SteamTagSearch.Parse(Sample);

        Assert.Equal(14220, total);
        Assert.Equal(2, rows.Count);

        Assert.Equal("730", rows[0].AppId);
        Assert.Equal("Counter-Strike 2", rows[0].Name);
        Assert.Equal("https://cdn/730/capsule_231x87.jpg", rows[0].Thumbnail);
        Assert.Equal("Free", rows[0].PriceText);
        Assert.Equal(0, rows[0].DiscountPercent);

        Assert.Equal("620", rows[1].AppId);
        Assert.Equal("$1.99", rows[1].PriceText);
        Assert.Equal(90, rows[1].DiscountPercent);
    }

    [Fact]
    public void HtmlEntitiesInTitlesAreDecoded()
    {
        var (rows, _) = SteamTagSearch.Parse(Sample);
        Assert.Equal("Portal 2 & Friends", rows[1].Name);
    }
}
