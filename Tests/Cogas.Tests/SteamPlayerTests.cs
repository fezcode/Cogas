using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class SteamPlayerTests
{
    const string Summary = """
        {"response":{"players":[{
            "steamid":"76561197960287930",
            "personaname":"Rabscuttle",
            "profileurl":"https://steamcommunity.com/id/rabscuttle/",
            "avatar":"https://avatars.steamstatic.com/small.jpg",
            "avatarfull":"https://avatars.steamstatic.com/full.jpg"
        }]}}
        """;

    [Fact]
    public void ParsesTheProfile()
    {
        var p = SteamWebApi.ParsePlayerSummaries(Summary)!;

        Assert.Equal("76561197960287930", p.SteamId);
        Assert.Equal("Rabscuttle", p.PersonaName);
        Assert.Equal("https://steamcommunity.com/id/rabscuttle/", p.ProfileUrl);
        Assert.Null(p.Level);
    }

    [Fact]
    public void PrefersTheFullSizeAvatar()
    {
        // The small avatar is too soft to show at card size.
        Assert.Equal("https://avatars.steamstatic.com/full.jpg",
            SteamWebApi.ParsePlayerSummaries(Summary)!.AvatarUrl);
    }

    [Fact]
    public void FallsBackToTheSmallAvatar()
    {
        const string json = """
            {"response":{"players":[{"steamid":"1","personaname":"X",
             "avatar":"https://avatars.steamstatic.com/small.jpg"}]}}
            """;
        Assert.Equal("https://avatars.steamstatic.com/small.jpg",
            SteamWebApi.ParsePlayerSummaries(json)!.AvatarUrl);
    }

    [Theory]
    [InlineData("""{"response":{"players":[]}}""")]
    [InlineData("""{"response":{}}""")]
    [InlineData("{}")]
    public void EmptyOrPrivateResponsesGiveNoPlayer(string json) =>
        Assert.Null(SteamWebApi.ParsePlayerSummaries(json));

    [Fact]
    public void RowsMissingAnIdOrNameAreSkipped()
    {
        const string json = """{"response":{"players":[{"steamid":"1"}]}}""";
        Assert.Null(SteamWebApi.ParsePlayerSummaries(json));
    }

    [Fact]
    public void ParsesTheLevel() =>
        Assert.Equal(42, SteamWebApi.ParseSteamLevel("""{"response":{"player_level":42}}"""));

    [Theory]
    [InlineData("""{"response":{}}""")]
    [InlineData("{}")]
    public void MissingLevelIsNull(string json) => Assert.Null(SteamWebApi.ParseSteamLevel(json));
}
