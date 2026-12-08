using Cogas.Models;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

/// <summary>What is fetched at startup, and what a sync fetches again.</summary>
public class ReviewSyncTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-rev-" + Guid.NewGuid().ToString("N"));
    readonly AppServices _services;
    readonly List<string> _asked = new();
    string? _details = """{"620":{"success":true,"data":{"metacritic":{"score":95,"url":"https://www.metacritic.com/game/portal-2"},"genres":[{"id":"1","description":"Puzzle"}]}}}""";
    string? _reviews = """{"query_summary":{"review_score_desc":"Overwhelmingly Positive","total_positive":98,"total_reviews":100}}""";

    public ReviewSyncTests()
    {
        Directory.CreateDirectory(_root);
        _services = new AppServices(_root);
        _services.Reviews.Fetch = (url, _) =>
        {
            _asked.Add(url);
            return Task.FromResult(url.Contains("appdetails") ? _details : url.Contains("appreviews") ? _reviews : null);
        };
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch { }
    }

    static LibraryItem Portal => new()
    {
        Title = "Portal 2",
        Entries = new() { new GameEntry { Source = GameSource.Steam, SourceId = "620", Title = "Portal 2" } },
    };

    [Fact]
    public async Task AGameSeenBeforeIsNotFetchedAgainEvenWhenNothingWasFound()
    {
        var fetch = _services.Reviews.Fetch;
        _services.Reviews.Fetch = (url, ct) => { _asked.Add(url); throw new HttpRequestException("offline"); };
        Assert.Null(await _services.Reviews.GetReviewAsync(Portal));
        Assert.NotEmpty(_asked);
        _asked.Clear();

        Assert.Null(await _services.Reviews.GetReviewAsync(Portal));

        Assert.Empty(_asked);
    }

    [Fact]
    public async Task AScoreWithoutACriticPartIsNotRetriedByItselfLater()
    {
        var norm = TitleNormalizer.Normalize("Portal 2");
        _services.Db.StoreMetaSet(norm, new StoreMetaRow(null, null, 0, false, Array.Empty<string>(), null));
        _services.Db.ReviewSet(new ReviewRow(null, null, null, 90, "Very Positive", null, null), norm);
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + Path.Combine(_root, "cogas.db")))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "UPDATE review_scores SET updated_utc='2020-01-01T00:00:00Z'";
            cmd.ExecuteNonQuery();
        }

        var data = await _services.Reviews.GetReviewAsync(Portal);

        Assert.Equal(90, data!.PositivePercent);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task ASyncFetchesAgainAndKeepsWhatItFinds()
    {
        var norm = TitleNormalizer.Normalize("Portal 2");
        _services.Db.StoreMetaSet(norm, new StoreMetaRow(null, null, 0, false, Array.Empty<string>(), null));
        _services.Db.ReviewSet(new ReviewRow(null, null, null, 50, "Mixed", null, null), norm);

        var data = await _services.Reviews.GetReviewAsync(Portal, force: true);

        Assert.Equal(95, data!.CriticScore);
        Assert.Equal(98, data.PositivePercent);
        Assert.Contains("Puzzle", _services.Reviews.StoreMetaFor(Portal)!.Genres);
    }

    [Fact]
    public async Task ASyncThatReachesNothingLeavesTheOldScoresAlone()
    {
        var norm = TitleNormalizer.Normalize("Portal 2");
        _services.Db.StoreMetaSet(norm, new StoreMetaRow(19.99m, "USD", 0, false, new[] { "Puzzle" }, null));
        _services.Db.ReviewSet(new ReviewRow(95, "Metacritic", null, 98, "Overwhelmingly Positive", null, null), norm);
        _details = null;
        _reviews = null;
        _services.Reviews.Fetch = (url, _) => throw new HttpRequestException("offline");

        var data = await _services.Reviews.GetReviewAsync(Portal, force: true);

        Assert.Equal(95, data!.CriticScore);
        Assert.Equal(19.99m, _services.Reviews.StoreMetaFor(Portal)!.Price);
    }

    [Fact]
    public void OnlyGamesNeverLookedUpNeedAFetch()
    {
        var seen = new LibraryItem { Title = "Seen", Entries = new() };
        _services.Db.StoreMetaSet(TitleNormalizer.Normalize("Seen"), new StoreMetaRow(null, null, 0, false, Array.Empty<string>(), null));
        Assert.False(_services.Reviews.NeedsFetch(seen));
        Assert.True(_services.Reviews.NeedsFetch(Portal));
    }
}
