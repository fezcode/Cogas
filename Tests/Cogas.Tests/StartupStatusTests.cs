using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class StartupStatusTests
{
    [Fact]
    public void StartsBusyAndStarting()
    {
        var status = new StartupStatus();

        Assert.True(status.IsBusy);
        Assert.True(status.IsStarting);
        Assert.False(status.IsDeterminate);
    }

    [Fact]
    public void AnUncountedPhaseStaysIndeterminate()
    {
        var status = new StartupStatus();

        status.Begin("Opening your library");

        Assert.Equal("Opening your library", status.Phase);
        Assert.False(status.IsDeterminate);
        Assert.Equal(0, status.Progress);
        Assert.Equal("", status.CountText);
    }

    [Fact]
    public void CountedStepsDriveTheProgressBar()
    {
        var status = new StartupStatus();

        status.BeginSteps("Scanning platforms", 4, "platforms");
        Assert.True(status.IsDeterminate);
        Assert.Equal(0, status.Progress);

        status.Step("Steam");
        Assert.Equal(25, status.Progress);
        Assert.Equal("1 of 4 platforms", status.CountText);
        Assert.Equal("Scanning platforms · Steam", status.Label);

        status.Step("Epic");
        status.Step("GOG");
        status.Step("Custom");
        Assert.Equal(100, status.Progress);
        Assert.Equal("4 of 4 platforms", status.CountText);
    }

    [Fact]
    public void TheLabelDropsTheSeparatorWhenThereIsNoDetail()
    {
        var status = new StartupStatus();

        status.Begin("Preparing the interface");

        Assert.Equal("Preparing the interface", status.Label);
    }

    [Fact]
    public void ReadyTakesTheOverlayDownButLeavesThePhaseRunning()
    {
        var status = new StartupStatus();
        status.BeginSteps("Loading artwork and scores", 10, "to fetch");

        status.Ready();

        Assert.False(status.IsStarting);
        Assert.True(status.IsBusy);
        Assert.Equal("Loading artwork and scores", status.Phase);
    }

    [Fact]
    public void FinishClearsEverything()
    {
        var status = new StartupStatus();
        status.BeginSteps("Scanning platforms", 4, "platforms");
        status.Step("Steam");

        status.Finish();

        Assert.False(status.IsBusy);
        Assert.False(status.IsStarting);
        Assert.False(status.IsDeterminate);
        Assert.Equal("", status.Phase);
        Assert.Equal("", status.CountText);
    }

    [Fact]
    public void ARescanAfterStartupDoesNotBringTheOverlayBack()
    {
        var status = new StartupStatus();
        status.Ready();
        status.Finish();

        status.BeginSteps("Scanning platforms", 8, "platforms");

        Assert.True(status.IsBusy);
        Assert.False(status.IsStarting);
    }

    [Fact]
    public void FailingBeforeReadyKeepsTheOverlayUpWithTheReason()
    {
        var status = new StartupStatus();
        status.Begin("Opening your library");

        status.Fail("database is locked");

        Assert.True(status.Failed);
        Assert.False(status.IsBusy);
        // There is nothing behind the overlay yet, so it stays and carries the news.
        Assert.True(status.IsStarting);
        Assert.Contains("database is locked", status.Label);
    }

    [Fact]
    public void FailingARescanLeavesTheAppVisible()
    {
        var status = new StartupStatus();
        status.Ready();
        status.Finish();

        status.BeginSteps("Scanning platforms", 8, "platforms");
        status.Fail("Steam scan failed");

        Assert.True(status.Failed);
        Assert.False(status.IsBusy);
        Assert.False(status.IsStarting);
    }

    [Fact]
    public void StepsFromManyThreadsAreAllCounted()
    {
        var status = new StartupStatus();
        const int total = 2000;
        status.BeginSteps("Loading artwork and scores", total, "to fetch");

        Parallel.For(0, total, _ => status.Step());

        Assert.Equal(total, status.Done);
        Assert.Equal(100, status.Progress);
    }

    [Fact]
    public void NotificationsAreHeldBackUntilTheBarWouldMove()
    {
        var status = new StartupStatus();
        status.BeginSteps("Loading artwork and scores", 1000, "to fetch");

        var raised = 0;
        status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartupStatus.Progress)) raised++;
        };

        for (var i = 0; i < 1000; i++) status.Step();

        // A thousand steps can only move a percentage bar a hundred times, so the
        // UI thread must not be woken a thousand times.
        Assert.Equal(1000, status.Done);
        Assert.InRange(raised, 1, 101);
    }
}
