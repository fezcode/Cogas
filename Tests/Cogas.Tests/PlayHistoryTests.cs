using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public sealed class PlayHistoryTests : IDisposable
{
    readonly string _root;
    readonly PlayHistoryService _history;

    public PlayHistoryTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cogas-playtests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _history = new PlayHistoryService(new Db(Path.Combine(_root, "test.db")));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void NothingIsRecordedUntilAGameIsLaunched() => Assert.Empty(_history.Recent());

    [Fact]
    public void ARecordedLaunchComesBack()
    {
        _history.Record("Portal 2");

        var only = Assert.Single(_history.Recent());
        Assert.Equal("Portal 2", only.Title);
        Assert.Equal(1, only.LaunchCount);
        Assert.True(only.LastPlayedUtc <= DateTime.UtcNow);
    }

    [Fact]
    public void RelaunchingCountsUpWithoutDuplicating()
    {
        _history.Record("Portal 2");
        _history.Record("Portal 2");
        _history.Record("Portal 2");

        var only = Assert.Single(_history.Recent());
        Assert.Equal(3, only.LaunchCount);
    }

    [Fact]
    public void MostRecentComesFirst()
    {
        _history.Record("Portal 2");
        Thread.Sleep(15);
        _history.Record("Hades");
        Thread.Sleep(15);
        _history.Record("Absolum");

        Assert.Equal(new[] { "Absolum", "Hades", "Portal 2" },
            _history.Recent().Select(r => r.Title).ToArray());
    }

    [Fact]
    public void ReplayingAGameMovesItBackToTheTop()
    {
        _history.Record("Portal 2");
        Thread.Sleep(15);
        _history.Record("Hades");
        Thread.Sleep(15);
        _history.Record("Portal 2");

        Assert.Equal(new[] { "Portal 2", "Hades" },
            _history.Recent().Select(r => r.Title).ToArray());
    }

    [Fact]
    public void HistoryFollowsAGameAcrossStores()
    {
        // The library merges these into one entry, so the history has to agree.
        _history.Record("The Witcher® 3: Wild Hunt");
        _history.Record("witcher 3 - wild hunt");

        var only = Assert.Single(_history.Recent());
        Assert.Equal(2, only.LaunchCount);
    }

    [Fact]
    public void LastPlayedLookupIsKeyedForTheLibrary()
    {
        _history.Record("Portal 2");

        var map = _history.LastPlayedByTitle();
        Assert.True(map.ContainsKey("portal 2"));
        Assert.False(map.ContainsKey("hades"));
    }

    [Fact]
    public void RecentRespectsItsLimit()
    {
        foreach (var t in new[] { "A", "B", "C", "D" }) { _history.Record(t); Thread.Sleep(5); }
        Assert.Equal(2, _history.Recent(2).Count);
    }

    [Fact]
    public void ClearForgetsEverything()
    {
        _history.Record("Portal 2");
        _history.Clear();
        Assert.Empty(_history.Recent());
    }
}
