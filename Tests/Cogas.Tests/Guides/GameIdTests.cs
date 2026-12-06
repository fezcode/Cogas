using Cogas.Models;
using Cogas.Models.Guides;
using Cogas.Services;
using Cogas.Services.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class GameIdTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "cogas-ids-" + Guid.NewGuid().ToString("N"));
    readonly Db _db;
    readonly FakeWikidata _wikidata = new();
    DateTime _now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

    public GameIdTests()
    {
        Directory.CreateDirectory(_dir);
        _db = new Db(Path.Combine(_dir, "cogas.db"));
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    GameIdService Service() => new(_db, _wikidata, () => _now);

    sealed class FakeWikidata : IWikidataGames
    {
        public Dictionary<string, string> ByStore { get; } = new();
        public Dictionary<string, string> ByTitle { get; } = new();
        public bool Down { get; set; }
        public List<string> Asked { get; } = new();

        public Task<WikidataMatch> ByStoreIdAsync(string property, string storeId, CancellationToken ct = default)
        {
            Asked.Add($"{property}={storeId}");
            if (Down) return Task.FromResult(WikidataMatch.Failed);
            return Task.FromResult(ByStore.TryGetValue($"{property}={storeId}", out var q)
                ? new WikidataMatch(LookupOutcome.Found, q) : WikidataMatch.NotFound);
        }

        public Task<WikidataMatch> ByTitleAsync(string title, CancellationToken ct = default)
        {
            Asked.Add("title=" + title);
            if (Down) return Task.FromResult(WikidataMatch.Failed);
            return Task.FromResult(ByTitle.TryGetValue(title, out var q)
                ? new WikidataMatch(LookupOutcome.Found, q) : WikidataMatch.NotFound);
        }
    }

    static GameEntry Entry(GameSource source, string id, string title = "Hades", bool installed = false) =>
        new() { Source = source, SourceId = id, Title = title, Installed = installed, LaunchUri = installed ? "x" : null };

    static LibraryItem Item(params GameEntry[] entries) => new() { Title = entries[0].Title, Entries = entries.ToList() };

    [Fact]
    public async Task ASteamGameIsMatchedByItsAppIdNotItsTitle()
    {
        _wikidata.ByStore["P1733=1145360"] = "Q59756366";
        _wikidata.ByTitle["Hades"] = "Q1";
        var id = await Service().ResolveAsync(Item(Entry(GameSource.Steam, "1145360")));
        Assert.Equal("wd:Q59756366", id.Value);
        Assert.Equal(new[] { "P1733=1145360" }, _wikidata.Asked);
    }

    [Fact]
    public async Task AGogGameIsMatchedByTitleBecauseWikidataKeepsNoNumericGogIds()
    {
        // Wikidata's GOG property (P2725) holds store slugs such as game/doom_1993, never
        // the product number GOG Galaxy reports, so asking by id would only waste a request.
        var item = Item(Entry(GameSource.Gog, "1207658924"));
        _wikidata.ByTitle[item.Title] = "Q2";

        Assert.Equal("wd:Q2", (await Service().ResolveAsync(item)).Value);
        Assert.Equal(new[] { "title=" + item.Title }, _wikidata.Asked);
    }

    [Fact]
    public async Task EpicAndXboxGamesGoStraightToTheTitle()
    {
        _wikidata.ByTitle["Hades"] = "Q59756366";
        var id = await Service().ResolveAsync(Item(Entry(GameSource.Epic, "min"), Entry(GameSource.WindowsStore, "Pkg_abc")));
        Assert.Equal("wd:Q59756366", id.Value);
        Assert.Equal(new[] { "title=Hades" }, _wikidata.Asked);
    }

    [Fact]
    public async Task AResolvedGameCostsNothingTheSecondTimeFromAnyOfItsListings()
    {
        _wikidata.ByStore["P1733=1145360"] = "Q59756366";
        var both = Item(Entry(GameSource.Steam, "1145360"), Entry(GameSource.Epic, "min"));
        await Service().ResolveAsync(both);
        _wikidata.Asked.Clear();

        var epicOnly = Item(Entry(GameSource.Epic, "min"));
        Assert.Equal("wd:Q59756366", Service().Known(epicOnly)!.Value);
        Assert.Equal("wd:Q59756366", (await Service().ResolveAsync(epicOnly)).Value);
        Assert.Empty(_wikidata.Asked);
    }

    [Fact]
    public async Task AGameWikidataDoesNotHaveKeepsOneLocalId()
    {
        var item = Item(Entry(GameSource.Custom, "7", "My Itch Game"));
        var first = await Service().ResolveAsync(item);
        Assert.True(first.IsLocal);
        Assert.Equal(first, await Service().ResolveAsync(item));
    }

    [Fact]
    public void AKnownIdIsAnsweredFromMemoryNotFromTheDatabaseEachTime()
    {
        var item = Item(Entry(GameSource.Steam, "1145360"));
        var service = Service();
        service.Remember(item, GameId.Parse("wd:Q59756366")!);
        Assert.Equal("wd:Q59756366", service.Known(item)!.Value);

        _db.GameIdRemove(item.Entries[0].Key); // behind the service's back: it has no reason to look again

        Assert.Equal("wd:Q59756366", service.Known(item)!.Value);
        service.Forget(item);
        Assert.Null(service.Known(item));
        Assert.Null(Service().Known(item));
    }

    [Fact]
    public async Task ALocalGameIsRetriedAfterAWeekAndNotBefore()
    {
        var item = Item(Entry(GameSource.Steam, "1145360"));
        var local = await Service().ResolveAsync(item);
        Assert.True(local.IsLocal);
        _wikidata.ByStore["P1733=1145360"] = "Q59756366";
        _wikidata.Asked.Clear();

        _now = _now.AddDays(6);
        Assert.Null(await Service().RetryLocalAsync(item));
        Assert.Empty(_wikidata.Asked);

        _now = _now.AddDays(2);
        Assert.Equal("wd:Q59756366", (await Service().RetryLocalAsync(item))!.Value);
        Assert.Equal("wd:Q59756366", Service().Known(item)!.Value);
        Assert.Null(await Service().RetryLocalAsync(item));
    }

    [Fact]
    public async Task ARetryThatFindsNothingWaitsAnotherWeek()
    {
        var item = Item(Entry(GameSource.Steam, "1"));
        await Service().ResolveAsync(item);
        _now = _now.AddDays(8);
        Assert.Null(await Service().RetryLocalAsync(item));
        _wikidata.Asked.Clear();
        _now = _now.AddDays(1);
        Assert.Null(await Service().RetryLocalAsync(item));
        Assert.Empty(_wikidata.Asked);
    }

    [Fact]
    public async Task WhenWikidataCannotBeReachedTheRetryDoesNotWait()
    {
        var item = Item(Entry(GameSource.Steam, "1145360"));
        _wikidata.Down = true;
        var local = await Service().ResolveAsync(item);
        Assert.True(local.IsLocal);

        _wikidata.Down = false;
        _wikidata.ByStore["P1733=1145360"] = "Q59756366";
        Assert.Equal("wd:Q59756366", (await Service().RetryLocalAsync(item))!.Value);
    }

    [Fact]
    public void AnIdChosenByHandIsRememberedAndCanBeCleared()
    {
        var item = Item(Entry(GameSource.Epic, "min"));
        Service().Remember(item, GameId.FromUserInput("https://www.wikidata.org/wiki/Q59756366")!);
        Assert.Equal("wd:Q59756366", Service().Known(item)!.Value);
        Service().Forget(item);
        Assert.Null(Service().Known(item));
    }

    // ---- responses recorded from wikidata.org ----

    [Fact]
    public void AStoreIdSearchResponseYieldsItemIds()
    {
        const string json = """
            {"batchcomplete":"","query":{"searchinfo":{"totalhits":1},"search":[{"ns":0,"title":"Q59756366","pageid":59649802,"size":349189,"wordcount":464,"snippet":"Hades","timestamp":"2026-11-10T05:42:38Z"}]}}
            """;
        Assert.Equal(new[] { "Q59756366" }, WikidataClient.ParseSearchIds(json));
        Assert.Empty(WikidataClient.ParseSearchIds("""{"batchcomplete":"","query":{"searchinfo":{"totalhits":0},"search":[]}}""")!);
        Assert.Null(WikidataClient.ParseSearchIds("""{"error":{"code":"ratelimited"}}"""));
        Assert.Null(WikidataClient.ParseSearchIds("<html>"));
    }

    [Fact]
    public void ATitleSearchResponseYieldsIdsAndLabels()
    {
        const string json = """
            {"searchinfo":{"search":"Hades"},"search":[
              {"id":"Q41410","label":"Hades","description":"Greek god of the underworld"},
              {"id":"Q59756366","label":"Hades","description":"2020 video game"},
              {"id":"Q104706071","label":"Hades II"},
              {"id":"P99","label":"not an item"},
              {"id":"Q5","description":"no label"}],"success":1}
            """;
        Assert.Equal(new[] { ("Q41410", "Hades"), ("Q59756366", "Hades"), ("Q104706071", "Hades II") },
            WikidataClient.ParseTitleHits(json));
        Assert.Empty(WikidataClient.ParseTitleHits("nope"));
    }

    [Fact]
    public void OnlyAnItemThatIsAGameCountsAsOne()
    {
        const string json = """
            {"entities":{
              "Q41410":{"type":"item","id":"Q41410","claims":{"P31":[{"mainsnak":{"snaktype":"value","property":"P31","datavalue":{"value":{"entity-type":"item","numeric-id":22989102,"id":"Q22989102"},"type":"wikibase-entityid"}}}]}},
              "Q59756366":{"type":"item","id":"Q59756366","claims":{"P31":[{"mainsnak":{"snaktype":"value","property":"P31","datavalue":{"value":{"entity-type":"item","numeric-id":7889,"id":"Q7889"},"type":"wikibase-entityid"}}}]}},
              "Q9":{"type":"item","id":"Q9","claims":{"P31":[{"mainsnak":{"snaktype":"novalue","property":"P31"}}]}},
              "Q10":{"type":"item","id":"Q10","claims":{}}},"success":1}
            """;
        var kinds = WikidataClient.ParseInstanceOf(json);
        Assert.False(WikidataClient.IsVideoGame(kinds["Q41410"]));
        Assert.True(WikidataClient.IsVideoGame(kinds["Q59756366"]));
        Assert.False(WikidataClient.IsVideoGame(kinds["Q9"]));
        Assert.False(WikidataClient.IsVideoGame(kinds["Q10"]));
        Assert.True(WikidataClient.IsVideoGame(new[] { "Q1066707" }));
    }

    // ---- played on ----

    [Fact]
    public void PlayedOnPrefersTheRunningThenTheLastLaunchedThenTheInstalledListing()
    {
        var steam = Entry(GameSource.Steam, "1145360", "Hades");
        var epic = Entry(GameSource.Epic, "min", "Hades - Epic", installed: true);
        var xbox = Entry(GameSource.WindowsStore, "Pkg_abc", "Hades (Xbox)");
        var item = Item(steam, epic, xbox);

        Assert.Equal(new PlayedOn("msstore", "Pkg_abc", "Hades (Xbox)"), PlayedOnPicker.Pick(item, xbox.Key, steam.Key));
        Assert.Equal(new PlayedOn("steam", "1145360", "Hades"), PlayedOnPicker.Pick(item, null, steam.Key));
        Assert.Equal(new PlayedOn("epic", "min", "Hades - Epic"), PlayedOnPicker.Pick(item, null, null));
        Assert.Equal(new PlayedOn("epic", "min", "Hades - Epic"), PlayedOnPicker.Pick(item, "Gog:gone", "Ea:gone"));
        Assert.Equal(new PlayedOn("steam", "1145360", "Hades"), PlayedOnPicker.Pick(Item(steam, xbox), null, null));
    }

    [Fact]
    public void EveryListingOfAGameIsRecordedForItsGameFile()
    {
        var item = Item(Entry(GameSource.Steam, "1145360"), Entry(GameSource.BattleNet, "bn1", "Hades BN"));
        Assert.Equal(new[] { new StoreListing("steam", "1145360", "Hades"), new StoreListing("battlenet", "bn1", "Hades BN") },
            PlayedOnPicker.Listings(item));
    }

    [Fact]
    public void TheLaunchLogRemembersWhichListingWasLaunched()
    {
        var history = new PlayHistoryService(_db);
        history.Record("Hades");
        Assert.Null(history.LastEntryKey("Hades"));
        history.Record("Hades", "Epic:min");
        Assert.Equal("Epic:min", history.LastEntryKey("HADES"));
        history.Record("Hades");
        Assert.Equal("Epic:min", history.LastEntryKey("Hades"));
        Assert.Null(history.LastEntryKey("Celeste"));
    }
}
