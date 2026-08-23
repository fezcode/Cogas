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
    public void CollectionsAreListedAlphabetically()
    {
        _collections.Create("Zelda-likes");
        _collections.Create("Backlog");
        _collections.Create("Finished");

        Assert.Equal(new[] { "Backlog", "Finished", "Zelda-likes" },
            _collections.All().Select(c => c.Name).ToArray());
    }
}
