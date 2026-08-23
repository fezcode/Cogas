using Cogas.Models;
using Cogas.ViewModels;
using Xunit;

namespace Cogas.Tests;

public class LastPlayedTextTests
{
    static GameItemViewModel Game(string title = "Against the Storm") => new(new LibraryItem
    {
        Title = title,
        Entries = new List<GameEntry>
        {
            new() { Source = GameSource.Steam, SourceId = "1336490", Title = title, Installed = true },
        },
    });

    [Fact]
    public void NeverPlayedShowsNoTooltipAtAll()
    {
        // Null, not empty: an empty string still renders an empty tooltip box, which
        // is exactly what showed up on hover.
        var game = Game();
        Assert.Null(game.LastPlayedText);
        Assert.False(game.HasBeenPlayed);
    }

    [Fact]
    public void ASingleLaunchReadsAsATime()
    {
        var game = Game();
        game.LastPlayedUtc = DateTime.UtcNow.AddMinutes(-12);
        game.LaunchCount = 1;

        Assert.Equal("Played 12 minutes ago", game.LastPlayedText);
    }

    [Fact]
    public void RepeatLaunchesAddTheCount()
    {
        var game = Game();
        game.LastPlayedUtc = DateTime.UtcNow.AddMinutes(-12);
        game.LaunchCount = 4;

        Assert.Equal("Played 12 minutes ago · 4 launches", game.LastPlayedText);
    }

    [Fact]
    public void SettingTheTimeRaisesTheTextChange()
    {
        // The sidebar row is already on screen when a launch happens, so the tooltip
        // has to update without waiting for a rescan.
        var game = Game();
        var raised = new List<string?>();
        game.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        game.LastPlayedUtc = DateTime.UtcNow;
        Assert.Contains(nameof(GameItemViewModel.LastPlayedText), raised);

        raised.Clear();
        game.LaunchCount = 2;
        Assert.Contains(nameof(GameItemViewModel.LastPlayedText), raised);
    }
}
