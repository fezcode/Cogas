using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class AchievementTests
{
    const string Player = """
        {"playerstats":{"steamID":"1","gameName":"Portal 2","success":true,"achievements":[
            {"apiname":"ACH_A","name":"Wake Up Call","description":"Get going.",
             "achieved":1,"unlocktime":1700000000},
            {"apiname":"ACH_B","name":"Bridge Over Troubling Water","description":"",
             "achieved":0,"unlocktime":0},
            {"apiname":"ACH_C","name":"Vertically Unchallenged","achieved":1,"unlocktime":1700000500}
        ]}}
        """;

    [Fact]
    public void CountsUnlockedAgainstTotal()
    {
        var s = SteamAchievements.ParsePlayerAchievements(Player);

        Assert.Equal(2, s.Unlocked);
        Assert.Equal(3, s.Total);
        Assert.Equal(67, s.Percent);
        Assert.True(s.Any);
    }

    [Fact]
    public void CarriesDisplayNamesFromTheSameCall()
    {
        // l=english makes GetPlayerAchievements return these, so GetSchemaForGame -
        // the expensive per-app call - is never needed.
        var s = SteamAchievements.ParsePlayerAchievements(Player);
        Assert.Equal("Wake Up Call", s.Achievements[0].DisplayName);
        Assert.Equal("Get going.", s.Achievements[0].Description);
    }

    [Fact]
    public void LockedAchievementsCarryNoUnlockTime()
    {
        var locked = SteamAchievements.ParsePlayerAchievements(Player).Achievements[1];
        Assert.False(locked.Unlocked);
        Assert.Null(locked.UnlockedUtc);
    }

    [Fact]
    public void UnlockTimeIsReadAsUtc()
    {
        var first = SteamAchievements.ParsePlayerAchievements(Player).Achievements[0];
        Assert.Equal(new DateTime(2023, 11, 14, 22, 13, 20, DateTimeKind.Utc), first.UnlockedUtc);
    }

    [Fact]
    public void MissingNameFallsBackToTheApiName()
    {
        const string json = """
            {"playerstats":{"achievements":[{"apiname":"ACH_X","achieved":0}]}}
            """;
        Assert.Equal("ACH_X", SteamAchievements.ParsePlayerAchievements(json).Achievements[0].DisplayName);
    }

    [Theory]
    [InlineData("""{"playerstats":{"success":false,"error":"Profile is not public"}}""")]
    [InlineData("""{"playerstats":{"achievements":[]}}""")]
    [InlineData("{}")]
    public void GamesWithoutAchievementsOrAccessGiveNone(string json)
    {
        var s = SteamAchievements.ParsePlayerAchievements(json);
        Assert.False(s.Any);
        Assert.Equal(0, s.Total);
        Assert.Equal(0, s.Percent);
    }

    [Fact]
    public void ParsesGlobalPercentagesAsNumbers()
    {
        const string json = """
            {"achievementpercentages":{"achievements":[
                {"name":"ACH_A","percent":52.4},{"name":"ACH_C","percent":2.3}]}}
            """;
        var p = SteamAchievements.ParseGlobalPercentages(json);

        Assert.Equal(52.4, p["ACH_A"], 3);
        Assert.Equal(2.3, p["ACH_C"], 3);
    }

    [Fact]
    public void ParsesGlobalPercentagesSentAsStrings()
    {
        // Steam has sent this field both ways over the years.
        const string json = """
            {"achievementpercentages":{"achievements":[{"name":"ACH_A","percent":"52.4"}]}}
            """;
        Assert.Equal(52.4, SteamAchievements.ParseGlobalPercentages(json)["ACH_A"], 3);
    }

    [Fact]
    public void RarityIsFoldedIntoTheSummary()
    {
        var s = SteamAchievements.ParsePlayerAchievements(Player);
        var merged = SteamAchievements.WithRarity(s, new Dictionary<string, double>
        {
            ["ACH_A"] = 52.4,
            ["ACH_C"] = 2.3,
        });

        Assert.Equal(52.4, merged.Achievements[0].GlobalPercent);
        Assert.Null(merged.Achievements[1].GlobalPercent);
    }

    [Fact]
    public void RarestUnlockedComesBackRarestFirst()
    {
        var merged = SteamAchievements.WithRarity(
            SteamAchievements.ParsePlayerAchievements(Player),
            new Dictionary<string, double> { ["ACH_A"] = 52.4, ["ACH_B"] = 0.1, ["ACH_C"] = 2.3 });

        // ACH_B is rarer but locked, so it must not appear.
        Assert.Equal(new[] { "ACH_C", "ACH_A" },
            merged.RarestUnlocked.Select(a => a.ApiName).ToArray());
    }

    [Fact]
    public void RarityMergeOnAnEmptySummaryIsSafe()
    {
        var merged = SteamAchievements.WithRarity(
            AchievementSummary.None, new Dictionary<string, double> { ["X"] = 1 });
        Assert.False(merged.Any);
    }
}
