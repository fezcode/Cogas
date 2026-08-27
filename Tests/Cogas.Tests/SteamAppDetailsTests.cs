using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class SteamAppDetailsTests
{
    const string Full = """
        {"620":{"success":true,"data":{
            "is_free":false,
            "metacritic":{"score":95,"url":"https://www.metacritic.com/game/portal-2"},
            "price_overview":{"currency":"GBP","initial":1999,"final":499,"discount_percent":75},
            "genres":[{"id":"1","description":"Action"},{"id":"25","description":"Adventure"}],
            "release_date":{"coming_soon":false,"date":"19 Apr, 2011"}
        }}}
        """;

    [Fact]
    public void ParsesEverythingFromOneResponse()
    {
        var d = SteamAppDetails.Parse(Full, "620");

        Assert.Equal(95, d.CriticScore);
        Assert.Equal("https://www.metacritic.com/game/portal-2", d.CriticUrl);
        Assert.Equal(4.99m, d.Price);
        Assert.Equal("GBP", d.Currency);
        Assert.Equal(75, d.DiscountPercent);
        Assert.False(d.IsFree);
        Assert.Equal(new[] { "Action", "Adventure" }, d.Genres);
        Assert.Equal("19 Apr, 2011", d.ReleaseDate);
    }

    [Fact]
    public void PriceIsConvertedFromMinorUnits()
    {
        // 499 minor units is 4.99, not 499.
        Assert.Equal(4.99m, SteamAppDetails.Parse(Full, "620").Price);
    }

    [Fact]
    public void UnsuccessfulResponseIsEmptyNotAnError()
    {
        // A throttled or unknown app answers this way; it is a normal outcome.
        var d = SteamAppDetails.Parse("""{"620":{"success":false}}""", "620");
        Assert.Equal(SteamAppDetails.Empty, d);
    }

    [Fact]
    public void ResponseForAnotherAppIdIsEmpty()
    {
        Assert.Equal(SteamAppDetails.Empty, SteamAppDetails.Parse(Full, "999"));
    }

    [Fact]
    public void MissingSectionsDegradeIndividually()
    {
        const string sparse = """{"620":{"success":true,"data":{"is_free":true}}}""";
        var d = SteamAppDetails.Parse(sparse, "620");

        Assert.True(d.IsFree);
        Assert.Null(d.Price);
        Assert.Null(d.CriticScore);
        Assert.Null(d.ReleaseDate);
        Assert.Empty(d.Genres);
        Assert.Equal(0, d.DiscountPercent);
    }

    const string Page = """
        {"620":{"success":true,"data":{
            "name":"Portal 2",
            "header_image":"https://cdn/apps/620/header.jpg",
            "short_description":"The &quot;Perpetual Testing Initiative&quot; expands co-op.",
            "developers":["Valve"],
            "publishers":["Valve","Electronic Arts"],
            "categories":[{"id":2,"description":"Single-player"},{"id":9,"description":"Co-op"}],
            "screenshots":[
                {"id":0,"path_thumbnail":"https://cdn/ss0.600x338.jpg","path_full":"https://cdn/ss0.jpg"},
                {"id":1,"path_thumbnail":"https://cdn/ss1.600x338.jpg","path_full":"https://cdn/ss1.jpg"}],
            "pc_requirements":{"minimum":"<strong>Minimum:</strong><br><ul><li><strong>OS:</strong> Windows 7</li></ul>"},
            "recommendations":{"total":389540}
        }}}
        """;

    [Fact]
    public void ParsesThePageFields()
    {
        var d = SteamAppDetails.Parse(Page, "620");

        Assert.Equal("Portal 2", d.Name);
        Assert.Equal("https://cdn/apps/620/header.jpg", d.HeaderImage);
        Assert.Equal(new[] { "Valve" }, d.Developers);
        Assert.Equal(new[] { "Valve", "Electronic Arts" }, d.Publishers);
        Assert.Equal(new[] { "Single-player", "Co-op" }, d.Categories);
        Assert.Equal(389540, d.RecommendationCount);
    }

    [Fact]
    public void ShortDescriptionComesBackAsPlainText()
    {
        // Steam encodes entities in this field; showing them raw looks broken.
        Assert.Equal("The \"Perpetual Testing Initiative\" expands co-op.",
            SteamAppDetails.Parse(Page, "620").ShortDescription);
    }

    [Fact]
    public void RequirementsAreFlattenedToReadableLines()
    {
        var lines = SteamAppDetails.Parse(Page, "620").RequirementsMinimum.Split((char)10);
        Assert.Equal(new[] { "Minimum:", "OS: Windows 7" }, lines);
    }

    [Fact]
    public void ScreenshotsKeepThumbnailAndFullSize()
    {
        var shots = SteamAppDetails.Parse(Page, "620").Screenshots;

        Assert.Equal(2, shots.Count);
        Assert.Equal("https://cdn/ss0.600x338.jpg", shots[0].Thumbnail);
        Assert.Equal("https://cdn/ss0.jpg", shots[0].Full);
    }

    [Fact]
    public void PageFieldsDegradeToEmptyWhenAbsent()
    {
        var d = SteamAppDetails.Parse("""{"620":{"success":true,"data":{"is_free":true}}}""", "620");

        Assert.Null(d.HeaderImage);
        Assert.Equal("", d.ShortDescription);
        Assert.Empty(d.Developers);
        Assert.Empty(d.Screenshots);
        Assert.Null(d.RecommendationCount);
    }

    [Fact]
    public void ZeroMetacriticScoreCountsAsNone()
    {
        const string json = """{"620":{"success":true,"data":{"metacritic":{"score":0}}}}""";
        Assert.Null(SteamAppDetails.Parse(json, "620").CriticScore);
    }

    [Fact]
    public void UndiscountedPriceStillParses()
    {
        const string json = """
            {"620":{"success":true,"data":{
                "price_overview":{"currency":"USD","final":2999,"discount_percent":0}}}}
            """;
        var d = SteamAppDetails.Parse(json, "620");

        Assert.Equal(29.99m, d.Price);
        Assert.Equal("USD", d.Currency);
        Assert.Equal(0, d.DiscountPercent);
    }

    [Fact]
    public void FreeGameHasNoPriceOverview()
    {
        const string json = """{"620":{"success":true,"data":{"is_free":true}}}""";
        var d = SteamAppDetails.Parse(json, "620");

        Assert.True(d.IsFree);
        Assert.Null(d.Price);
    }
}
