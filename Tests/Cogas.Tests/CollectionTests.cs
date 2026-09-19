using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public sealed class CollectionTests : IDisposable
{
    readonly string _root;
    readonly CollectionService _collections;

    public CollectionTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cogas-collectiontests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _collections = new CollectionService(new Db(Path.Combine(_root, "test.db")));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void CreatedCollectionStartsEmptyAndIsListed()
    {
        var made = _collections.Create("Backlog");
        var all = _collections.All();

        Assert.Equal("Backlog", made.Name);
        Assert.Equal(0, made.Count);
        Assert.Single(all);
        Assert.Equal("Backlog", all[0].Name);
    }

    [Fact]
    public void AddingGamesUpdatesTheCount()
    {
        var c = _collections.Create("Backlog");
        _collections.Add(c.Id, "Portal 2");
        _collections.Add(c.Id, "Hades");

        Assert.Equal(2, _collections.All().Single().Count);
    }

    [Fact]
    public void AddingTheSameGameTwiceCountsOnce()
    {
        var c = _collections.Create("Backlog");
        _collections.Add(c.Id, "Portal 2");
        _collections.Add(c.Id, "Portal 2");

        Assert.Equal(1, _collections.All().Single().Count);
    }

    [Fact]
    public void MembershipFollowsTheGameAcrossStores()
    {
        // The library merges these into one entry; the collection has to agree.
        var c = _collections.Create("Finished");
        _collections.Add(c.Id, "The Witcher® 3: Wild Hunt");

        var members = _collections.Memberships()[c.Id];
        Assert.Contains(CollectionService.KeyFor("witcher 3 - wild hunt"), members);
    }

    [Fact]
    public void RemovingAGameLeavesTheCollection()
    {
        var c = _collections.Create("Backlog");
        _collections.Add(c.Id, "Portal 2");
        _collections.Remove(c.Id, "Portal 2");

        Assert.Equal(0, _collections.All().Single().Count);
        Assert.Single(_collections.All());
    }

    [Fact]
    public void AGameCanSitInSeveralCollections()
    {
        var backlog = _collections.Create("Backlog");
        var coop = _collections.Create("Co-op");
        _collections.Add(backlog.Id, "It Takes Two");
        _collections.Add(coop.Id, "It Takes Two");

        var memberships = _collections.Memberships();
        var key = CollectionService.KeyFor("It Takes Two");
        Assert.Contains(key, memberships[backlog.Id]);
        Assert.Contains(key, memberships[coop.Id]);
    }

    [Fact]
    public void DeletingACollectionDropsItsMembershipsToo()
    {
        var c = _collections.Create("Backlog");
        _collections.Add(c.Id, "Portal 2");
        _collections.Delete(c.Id);

        Assert.Empty(_collections.All());
        Assert.Empty(_collections.Memberships());
    }

    [Fact]
    public void RenameKeepsTheGames()
    {
        var c = _collections.Create("Backlog");
        _collections.Add(c.Id, "Portal 2");
        _collections.Rename(c.Id, "Someday");

        var only = _collections.All().Single();
        Assert.Equal("Someday", only.Name);
        Assert.Equal(1, only.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ANameIsRequired(string name) =>
        Assert.Throws<ArgumentException>(() => _collections.Create(name));

    [Fact]
    public void NamesAreTrimmed() =>
        Assert.Equal("Backlog", _collections.Create("  Backlog  ").Name);

    [Fact]
    public void DeletingOneCollectionLeavesTheOthersIntact()
    {
        var backlog = _collections.Create("Backlog");
        var coop = _collections.Create("Co-op");
        _collections.Add(backlog.Id, "Portal 2");
        _collections.Add(coop.Id, "It Takes Two");

        _collections.Delete(backlog.Id);

        var only = _collections.All().Single();
        Assert.Equal("Co-op", only.Name);
        Assert.Equal(1, only.Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RenamingToAnEmptyNameIsRefused(string name)
    {
        var c = _collections.Create("Backlog");

        Assert.Throws<ArgumentException>(() => _collections.Rename(c.Id, name));
        Assert.Equal("Backlog", _collections.All().Single().Name);
    }

    [Fact]
    public void RenameTrimsTheName()
    {
        var c = _collections.Create("Backlog");
        _collections.Rename(c.Id, "  Someday  ");

        Assert.Equal("Someday", _collections.All().Single().Name);
    }

    [Fact]
    public void OverlongNamesAreClampedOnCreateAndRename()
    {
        var c = _collections.Create(new string('a', 80));
        Assert.Equal(60, _collections.All().Single().Name.Length);

        _collections.Rename(c.Id, new string('b', 80));
        Assert.Equal(60, _collections.All().Single().Name.Length);
    }

    [Fact]
    public void SteamCategoriesBecomeCollections()
    {
        var cats = new Dictionary<string, List<string>>
        {
            ["Backlog"] = new() { "620", "292030" },
            ["Favorites"] = new() { "620" },
        };
        var games = new[] { ("620", "Portal 2"), ("292030", "The Witcher 3") };

        var added = _collections.ImportSteamCategories(cats, games);

        Assert.Equal(3, added);
        var all = _collections.All().ToDictionary(c => c.Name, c => c.Count);
        Assert.Equal(2, all["Backlog"]);
        Assert.Equal(1, all["Favorites"]);
    }

    [Fact]
    public void ImportReusesACollectionThatAlreadyExists()
    {
        var existing = _collections.Create("Backlog");
        var cats = new Dictionary<string, List<string>> { ["backlog"] = new() { "620" } };

        _collections.ImportSteamCategories(cats, new[] { ("620", "Portal 2") });

        var only = _collections.All().Single();
        Assert.Equal(existing.Id, only.Id);
        Assert.Equal("Backlog", only.Name);
        Assert.Equal(1, only.Count);
    }

    [Fact]
    public void ImportingTwiceChangesNothingTheSecondTime()
    {
        var cats = new Dictionary<string, List<string>> { ["Backlog"] = new() { "620" } };
        var games = new[] { ("620", "Portal 2") };

        _collections.ImportSteamCategories(cats, games);
        _collections.ImportSteamCategories(cats, games);

        Assert.Single(_collections.All());
        Assert.Equal(1, _collections.All().Single().Count);
    }

    // The count drives what the import button reports, so it has to mean "newly
    // filed". Counting every membership Steam lists makes a repeat import claim it
    // imported the whole library again — and writes every row a second time.
    [Fact]
    public void ReimportingCountsOnlyWhatIsNew()
    {
        var cats = new Dictionary<string, List<string>> { ["Backlog"] = new() { "620", "292030" } };
        var games = new[] { ("620", "Portal 2"), ("292030", "The Witcher 3") };

        Assert.Equal(2, _collections.ImportSteamCategories(cats, games));
        Assert.Equal(0, _collections.ImportSteamCategories(cats, games));
    }

    [Fact]
    public void AMembershipTheUserMadeByHandIsNotCountedAsImported()
    {
        var c = _collections.Create("Backlog");
        _collections.Add(c.Id, "Portal 2");

        Assert.Equal(0, _collections.ImportSteamCategories(
            new Dictionary<string, List<string>> { ["Backlog"] = new() { "620" } },
            new[] { ("620", "Portal 2") }));
        Assert.Equal(1, _collections.All().Single().Count);
    }

    // Two appids can normalize to one title (a game and its demo, a regional SKU).
    // The second is already filed by the time it comes round, so it is not new.
    [Fact]
    public void TwoAppIdsForOneTitleAreOneMembership()
    {
        var cats = new Dictionary<string, List<string>> { ["Backlog"] = new() { "620", "621" } };

        Assert.Equal(1, _collections.ImportSteamCategories(
            cats, new[] { ("620", "Portal 2"), ("621", "portal 2") }));
        Assert.Equal(1, _collections.All().Single().Count);
    }

    [Fact]
    public void GamesTheLibraryHasNotScannedAreSkipped()
    {
        // No title to key a membership on, so the category is empty and not created.
        var cats = new Dictionary<string, List<string>> { ["Backlog"] = new() { "999999" } };

        Assert.Equal(0, _collections.ImportSteamCategories(cats, new[] { ("620", "Portal 2") }));
        Assert.Empty(_collections.All());
    }

    [Fact]
    public void ImportNeverRemovesAnExistingMembership()
    {
        var c = _collections.Create("Backlog");
        _collections.Add(c.Id, "Hades");

        _collections.ImportSteamCategories(
            new Dictionary<string, List<string>> { ["Backlog"] = new() { "620" } },
            new[] { ("620", "Portal 2") });

        Assert.Equal(2, _collections.All().Single().Count);
    }

    [Fact]
    public void CollectionsAreListedAlphabetically()
    {
        _collections.Create("Zelda-likes");
        _collections.Create("Backlog");
        _collections.Create("Finished");

        Assert.Equal(new[] { "Backlog", "Finished", "Zelda-likes" },
            _collections.All().Select(c => c.Name).ToArray());
    }
}
