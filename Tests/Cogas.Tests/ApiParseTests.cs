using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class ApiParseTests
{
    [Fact]
    public void SteamOwnedGamesParse()
    {
        const string json = """
            {"response":{"game_count":2,"games":[
                {"appid":620,"name":"Portal 2","playtime_forever":100},
                {"appid":292030,"name":"The Witcher 3: Wild Hunt","playtime_forever":9000}
            ]}}
            """;
        var games = SteamWebApi.ParseOwnedGames(json);
        Assert.Equal(2, games.Count);
        Assert.Contains(games, g => g.AppId == "620" && g.Title == "Portal 2");
    }

    [Fact]
    public void SteamOwnedGamesEmptyResponse()
    {
        Assert.Empty(SteamWebApi.ParseOwnedGames("""{"response":{}}"""));
    }

    [Fact]
    public void SteamOwnedGamesKeepsPlaytime()
    {
        // Steam already sends these on every row; the point of the record is that we
        // stop throwing them away.
        const string json = """
            {"response":{"games":[
                {"appid":620,"name":"Portal 2","playtime_forever":312,
                 "playtime_2weeks":45,"rtime_last_played":1700000000}
            ]}}
            """;
        var g = SteamWebApi.ParseOwnedGames(json).Single();

        Assert.Equal(312, g.PlaytimeMinutes);
        Assert.Equal(45, g.Playtime2WeeksMinutes);
        Assert.Equal(new DateTime(2023, 11, 14, 22, 13, 20, DateTimeKind.Utc), g.LastPlayedUtc);
    }

    [Fact]
    public void SteamOwnedGamesTreatsMissingPlaytimeAsZero()
    {
        const string json = """
            {"response":{"games":[{"appid":620,"name":"Portal 2"}]}}
            """;
        var g = SteamWebApi.ParseOwnedGames(json).Single();

        Assert.Equal(0, g.PlaytimeMinutes);
        Assert.Equal(0, g.Playtime2WeeksMinutes);
        Assert.Null(g.LastPlayedUtc);
    }

    [Fact]
    public void SteamOwnedGamesTreatsNeverPlayedEpochAsNull()
    {
        // Steam sends rtime_last_played 0 for a game that has never been started.
        // Passing that through would date it to 1970.
        const string json = """
            {"response":{"games":[
                {"appid":620,"name":"Portal 2","playtime_forever":0,"rtime_last_played":0}
            ]}}
            """;
        Assert.Null(SteamWebApi.ParseOwnedGames(json).Single().LastPlayedUtc);
    }

    [Fact]
    public void GogOwnedPageParse()
    {
        const string json = """
            {"totalPages":3,"products":[
                {"id":1207664663,"title":"The Witcher 3","image":"//images.gog-statics.com/abc"},
                {"id":2,"title":"No Image Game"}
            ]}
            """;
        var (items, totalPages) = GogApi.ParseOwnedPage(json);
        Assert.Equal(3, totalPages);
        Assert.Equal(2, items.Count);
        Assert.Equal("https://images.gog-statics.com/abc.jpg", items[0].Cover);
        Assert.Null(items[1].Cover);
    }

    [Fact]
    public void GogExtractCodeFromUrl()
    {
        Assert.Equal("abc123",
            GogApi.ExtractCode("https://embed.gog.com/on_login_success?origin=client&code=abc123"));
        Assert.Equal("rawcode1234567", GogApi.ExtractCode("rawcode1234567"));
        Assert.Null(GogApi.ExtractCode(""));
    }

    [Fact]
    public void EpicExtractCodeFromJsonBlob()
    {
        const string blob = """{"redirectUrl":"x","authorizationCode":"deadbeef1234","sid":null}""";
        Assert.Equal("deadbeef1234", EpicApi.ExtractCode(blob));
        Assert.Equal("a1b2c3d4a1b2c3d4a1b2c3d4a1b2c3d4",
            EpicApi.ExtractCode("a1b2c3d4a1b2c3d4a1b2c3d4a1b2c3d4"));
    }

    [Fact]
    public void EpicLibraryPageParse()
    {
        const string json = """
            {"records":[
                {"namespace":"fn","catalogItemId":"item1","appName":"Fortnite"},
                {"namespace":"ue","catalogItemId":"asset","appName":"SomeUnrealAsset"}
            ],"responseMetadata":{"nextCursor":"abc"}}
            """;
        var (items, next) = EpicApi.ParseLibraryPage(json);
        Assert.Single(items); // "ue" namespace filtered out
        Assert.Equal("abc", next);
    }

    [Fact]
    public void EpicCatalogItemsParse()
    {
        const string json = """
            {"item1":{
                "title":"Fortnite",
                "categories":[{"path":"games"},{"path":"applications"}],
                "keyImages":[{"type":"OfferImageTall","url":"https://img/tall.jpg"}]
             },
             "item2":{
                "title":"Some DLC",
                "mainGameItem":{"id":"parent"},
                "categories":[{"path":"addons"}]
             }}
            """;
        var items = EpicApi.ParseCatalogItems(json);
        Assert.True(items["item1"].IsGame);
        Assert.Equal("https://img/tall.jpg", items["item1"].Cover);
        Assert.False(items["item2"].IsGame);
    }

    [Fact]
    public void ItadSearchParse()
    {
        const string json = """
            [{"id":"018d937e-b5f2","slug":"the-witcher-3","title":"The Witcher 3: Wild Hunt","type":"game","mature":false}]
            """;
        var results = ItadClient.ParseSearch(json);
        var r = Assert.Single(results);
        Assert.Equal("018d937e-b5f2", r.Id);
        Assert.Equal("The Witcher 3: Wild Hunt", r.Title);
    }

    [Fact]
    public void ItadPricesParse()
    {
        const string json = """
            [{"id":"018d937e-b5f2",
              "historyLow":{"all":{"amount":4.99,"currency":"USD"},"y1":{"amount":6.99,"currency":"USD"}},
              "deals":[
                {"shop":{"id":61,"name":"Steam"},
                 "price":{"amount":9.99,"amountInt":999,"currency":"USD"},
                 "regular":{"amount":39.99,"amountInt":3999,"currency":"USD"},
                 "cut":75,"url":"https://store.steampowered.com/app/292030"},
                {"shop":{"id":35,"name":"GOG"},
                 "price":{"amount":7.99,"amountInt":799,"currency":"USD"},
                 "regular":{"amount":39.99,"amountInt":3999,"currency":"USD"},
                 "cut":80,"url":"https://gog.com/game/witcher3"}
              ]}]
            """;
        var prices = ItadClient.ParsePrices(json);
        var game = Assert.Single(prices);
        Assert.Equal(4.99m, game.HistoryLow);
        Assert.Equal(2, game.Deals.Count);
        Assert.Equal("GOG", game.Deals[0].Shop); // sorted cheapest-first
        Assert.Equal(7.99m, game.Deals[0].Price);
        Assert.Equal(75, game.Deals[1].Cut);
    }

    [Fact]
    public void ItadDealsParse()
    {
        const string json = """
            {"nextOffset":20,"hasMore":true,"list":[
                {"id":"g1","slug":"game-one","title":"Game One","type":"game",
                 "deal":{"shop":{"id":61,"name":"Steam"},
                         "price":{"amount":1.99,"currency":"EUR"},
                         "regular":{"amount":19.99,"currency":"EUR"},
                         "cut":90,"url":"https://example/deal"}}
            ]}
            """;
        var (deals, hasMore, nextOffset) = ItadClient.ParseDeals(json);
        var d = Assert.Single(deals);
        Assert.Equal("Game One", d.Title);
        Assert.Equal(1.99m, d.Price);
        Assert.Equal(90, d.Cut);
        Assert.True(hasMore);
        Assert.Equal(20, nextOffset);
    }
}
