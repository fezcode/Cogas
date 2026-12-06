using Cogas.Services;
using Xunit;

namespace Cogas.Tests.Guides;

public class RunningGameTests
{
    int _steam;
    int _changes;

    RunningGame New()
    {
        var running = new RunningGame(null, () => _steam);
        running.Changed += () => _changes++;
        return running;
    }

    [Fact]
    public void ASessionCogasIsTimingIsTheRunningGame()
    {
        var running = New();
        Assert.Null(running.Current);
        running.OnSessionStarted("Hades", "Epic:min");
        Assert.Equal(new RunningInfo("Hades", "Epic:min"), running.Current);
        running.OnSessionEnded("Celeste");
        Assert.NotNull(running.Current);
        running.OnSessionEnded("Hades");
        Assert.Null(running.Current);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void AGameStartedFromSteamIsSeenOnThePoll()
    {
        var running = New();
        _steam = 1145360;
        running.Poll();
        Assert.Equal(new RunningInfo(null, "Steam:1145360"), running.Current);
        running.Poll();
        Assert.Equal(1, _changes);
        _steam = 0;
        running.Poll();
        Assert.Null(running.Current);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void ATimedSessionWinsOverWhatSteamReports()
    {
        var running = New();
        _steam = 1145360;
        running.Poll();
        running.OnSessionStarted("Celeste", "Epic:salt");
        Assert.Equal("Celeste", running.Current!.Title);
        running.OnSessionEnded("Celeste");
        Assert.Equal("Steam:1145360", running.Current!.EntryKey);
    }

    [Fact]
    public void ARegistryThatCannotBeReadMeansNothingIsRunning()
    {
        var running = new RunningGame(null, () => throw new UnauthorizedAccessException());
        running.Poll();
        Assert.Null(running.Current);
    }

    [Fact]
    public void AListenerThatThrowsDoesNotBreakTheState()
    {
        var running = New();
        running.Changed += () => throw new InvalidOperationException();
        running.OnSessionStarted("Hades", null);
        Assert.Equal("Hades", running.Current!.Title);
    }
}
