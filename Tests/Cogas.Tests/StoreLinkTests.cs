using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class StoreLinkTests
{
    static GameEntry Entry(GameSource source, string id, string title = "A Game") => new()
    {
        Source = source,
        SourceId = id,
        Title = title,
        Installed = true,
    };

    [Fact]
    public void SteamDbLinksToTheAppId() =>
        // Age of Empires IV, as it appears in a real library.
        Assert.Equal("https://steamdb.info/app/1466860/",
            StoreLinks.SteamDbFor(Entry(GameSource.Steam, "1466860")));

    [Theory]
    [InlineData(GameSource.Gog, "1207664663")]
    [InlineData(GameSource.Epic, "fortnite")]
    [InlineData(GameSource.Ubisoft, "635")]
    [InlineData(GameSource.WindowsStore, "39C668CD.LaraCroftGO_r7bfsmp40f67j")]
    [InlineData(GameSource.Custom, "3")]
    public void SteamDbIsSteamOnly(GameSource source, string id) =>
        // A Ubisoft id like "635" is a valid Steam appid shape, so the guard has to be
        // the source, not the format.
        Assert.Null(StoreLinks.SteamDbFor(Entry(source, id)));

    [Theory]
    [InlineData("")]
    [InlineData("Battlefield 1")]
    [InlineData("620x")]
    public void SteamDbNeedsARealAppId(string id) =>
        // Some providers key on title; that would build a URL pointing at another game.
        Assert.Null(StoreLinks.SteamDbFor(Entry(GameSource.Steam, id)));

    [Fact]
    public void SteamStorePageStillUsesTheAppId() =>
        Assert.Equal("https://store.steampowered.com/app/1466860/",
            StoreLinks.For(Entry(GameSource.Steam, "1466860")));
}
