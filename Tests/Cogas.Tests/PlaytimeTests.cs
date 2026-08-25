using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class PlaytimeTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData(0, "Never played")]
    [InlineData(1, "1 min")]
    [InlineData(59, "59 min")]
    [InlineData(60, "1 h")]
    [InlineData(90, "1.5 h")]
    [InlineData(210, "3.5 h")]
    [InlineData(599, "10 h")]
    [InlineData(600, "10 h")]
    [InlineData(2820, "47 h")]
    public void FormatsMinutes(int? minutes, string expected) =>
        Assert.Equal(expected, Playtime.Text(minutes));

    [Fact]
    public void UnknownAndNeverPlayedAreDifferentThings()
    {
        // A store that reports nothing must not be shown as a game you never played.
        Assert.Equal("", Playtime.Text(null));
        Assert.Equal("Never played", Playtime.Text(0));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData(0, "")]
    [InlineData(2820, "47 h")]
    public void BadgeStaysEmptyUntilThereIsSomethingToShow(int? minutes, string expected) =>
        Assert.Equal(expected, Playtime.Badge(minutes));

    [Fact]
    public void ItemTakesTheLargestPlaytimeNotTheSum()
    {
        // Owning a game on two stores does not mean the hours add up.
        var item = new LibraryItem
        {
            Title = "Portal 2",
            Entries = new List<GameEntry>
            {
                new() { Source = GameSource.Steam, SourceId = "620", Title = "Portal 2", PlaytimeMinutes = 300 },
                new() { Source = GameSource.Gog, SourceId = "g1", Title = "Portal 2", PlaytimeMinutes = 120 },
            },
        };

        Assert.Equal(300, item.PlaytimeMinutes);
        Assert.True(item.HasStorePlaytime);
    }

    [Fact]
    public void ItemReportsNoPlaytimeWhenNoStoreGaveAny()
    {
        var item = new LibraryItem
        {
            Title = "Some Game",
            Entries = new List<GameEntry>
            {
                new() { Source = GameSource.Epic, SourceId = "e1", Title = "Some Game" },
            },
        };

        Assert.Null(item.PlaytimeMinutes);
        Assert.False(item.HasStorePlaytime);
        Assert.Null(item.StoreLastPlayedUtc);
    }

    [Fact]
    public void ItemTakesTheMostRecentStorePlay()
    {
        var older = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var newer = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var item = new LibraryItem
        {
            Title = "Portal 2",
            Entries = new List<GameEntry>
            {
                new() { Source = GameSource.Steam, SourceId = "620", Title = "Portal 2", StoreLastPlayedUtc = older },
                new() { Source = GameSource.Gog, SourceId = "g1", Title = "Portal 2", StoreLastPlayedUtc = newer },
            },
        };

        Assert.Equal(newer, item.StoreLastPlayedUtc);
    }
}
