using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class SteamWishlistTests
{
    [Fact]
    public void RankedGamesComeFirstInTheUsersOrder()
    {
        // Priority 0 is "never ranked", not "top of the list".
        var json = """
        { "response": { "items": [
          { "appid": 100, "priority": 0, "date_added": 1700000000 },
          { "appid": 200, "priority": 2, "date_added": 1600000000 },
          { "appid": 300, "priority": 1, "date_added": 1500000000 },
          { "appid": 400, "priority": 0, "date_added": 1800000000 }
        ]}}
        """;

        var list = SteamWebApi.ParseWishlist(json);

        Assert.Equal(new[] { "300", "200", "400", "100" }, list.Select(w => w.AppId));
    }

    [Fact]
    public void UnrankedPileIsNewestFirst()
    {
        var json = """
        { "response": { "items": [
          { "appid": 1, "priority": 0, "date_added": 1000 },
          { "appid": 2, "priority": 0, "date_added": 3000 },
          { "appid": 3, "priority": 0, "date_added": 2000 }
        ]}}
        """;

        Assert.Equal(new[] { "2", "3", "1" },
            SteamWebApi.ParseWishlist(json).Select(w => w.AppId));
    }

    [Fact]
    public void EmptyOrMalformedResponsesYieldEmptyLists()
    {
        Assert.Empty(SteamWebApi.ParseWishlist("{}"));
        Assert.Empty(SteamWebApi.ParseWishlist("""{"response": {}}"""));
        Assert.Empty(SteamWebApi.ParseWishlist("""{"response": {"items": []}}"""));
    }
}
