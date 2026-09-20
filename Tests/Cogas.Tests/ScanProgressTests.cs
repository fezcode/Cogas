using Cogas.Models;
using Cogas.Providers;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public sealed class ScanProgressTests : IDisposable
{
    readonly string _root;
    readonly Db _db;

    public ScanProgressTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cogas-scanprogress-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _db = new Db(Path.Combine(_root, "test.db"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    /// <summary>A provider that reports one game, after an optional pause.</summary>
    sealed class FakeProvider : IGameProvider
    {
        readonly int _delayMs;
        public GameSource Source { get; }

        public FakeProvider(GameSource source, int delayMs = 0)
        {
            Source = source;
            _delayMs = delayMs;
        }

        public async Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default)
        {
            if (_delayMs > 0) await Task.Delay(_delayMs, ct);
            return new List<GameEntry>
            {
                new()
                {
                    Source = Source,
                    SourceId = Source.ToString(),
                    Title = Source + " Game",
                    Installed = true,
                },
            };
        }
    }

    /// <summary>A provider that always throws.</summary>
    sealed class BrokenProvider : IGameProvider
    {
        public GameSource Source => GameSource.Ubisoft;

        public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) =>
            throw new InvalidOperationException("no registry");
    }

    LibraryService Build(params IGameProvider[] providers) => new(
        providers, _db, new SettingsService(_db), new SteamWebApi(), new GogApi(), new EpicApi());

    [Fact]
    public void PlatformCountIsWhatTheProgressBarNeeds()
    {
        var service = Build(
            new FakeProvider(GameSource.Steam),
            new FakeProvider(GameSource.Gog),
            new FakeProvider(GameSource.Epic));

        Assert.Equal(3, service.PlatformCount);
    }

    [Fact]
    public async Task EveryPlatformReportsExactlyOnce()
    {
        var service = Build(
            new FakeProvider(GameSource.Steam, delayMs: 30),
            new FakeProvider(GameSource.Gog),
            new FakeProvider(GameSource.Epic, delayMs: 10));

        var reported = new List<string>();
        await service.ScanAsync(progress: p => { lock (reported) reported.Add(p); });

        Assert.Equal(3, reported.Count);
        Assert.Equal(3, reported.Distinct().Count());
    }

    [Fact]
    public async Task AFailedPlatformStillReportsProgress()
    {
        // Otherwise the bar would stop short of the end whenever a store is missing.
        var service = Build(new FakeProvider(GameSource.Steam), new BrokenProvider());

        var reported = 0;
        var warnings = new List<string>();
        var items = await service.ScanAsync(
            warn: w => { lock (warnings) warnings.Add(w); },
            progress: _ => Interlocked.Increment(ref reported));

        Assert.Equal(2, reported);
        Assert.Single(warnings);
        Assert.Single(items);
    }

    [Fact]
    public async Task ProgressIsOptional()
    {
        var service = Build(new FakeProvider(GameSource.Steam));

        var items = await service.ScanAsync();

        Assert.Single(items);
    }

    [Fact]
    public async Task ProgressCountReachesThePlatformCount()
    {
        var service = Build(
            new FakeProvider(GameSource.Steam),
            new FakeProvider(GameSource.Gog, delayMs: 20),
            new FakeProvider(GameSource.Epic),
            new BrokenProvider());

        var status = new StartupStatus();
        status.BeginSteps("Scanning platforms", service.PlatformCount, "platforms");
        await service.ScanAsync(progress: p => status.Step(p));

        Assert.Equal(service.PlatformCount, status.Done);
        Assert.Equal(100, status.Progress);
        Assert.Equal("4 of 4 platforms", status.CountText);
    }
}
