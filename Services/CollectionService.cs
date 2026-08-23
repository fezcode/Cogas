using Cogas.Models;

namespace Cogas.Services;

/// <summary>One user-made grouping of games, with how many are currently in it.</summary>
public sealed record GameCollection(long Id, string Name, int Count);

/// <summary>
/// User-defined collections — Backlog, Finished, Co-op night.
///
/// Membership is keyed by normalized title, the same key the library uses to merge a
/// game across stores, so putting a game in a collection follows it whichever
/// storefront it was found through and survives a rescan.
/// </summary>
public sealed class CollectionService
{
    readonly Db _db;

    public CollectionService(Db db) => _db = db;

    public static string KeyFor(string title) => TitleNormalizer.Normalize(title);

    /// <summary>Collections with their current sizes, ordered by name.</summary>
    public List<GameCollection> All()
    {
        var counts = _db.CollectionMemberships()
            .GroupBy(m => m.CollectionId)
            .ToDictionary(g => g.Key, g => g.Count());

        return _db.CollectionsAll()
            .Select(c => new GameCollection(c.Id, c.Name, counts.TryGetValue(c.Id, out var n) ? n : 0))
            .ToList();
    }

    /// <summary>Normalized titles per collection, for filtering the scanned library.</summary>
    public Dictionary<long, HashSet<string>> Memberships() => _db.CollectionMemberships()
        .GroupBy(m => m.CollectionId)
        .ToDictionary(g => g.Key, g => g.Select(m => m.TitleNorm).ToHashSet(StringComparer.Ordinal));

    public GameCollection Create(string name)
    {
        name = Clean(name);
        var id = _db.CollectionCreate(name);
        return new GameCollection(id, name, 0);
    }

    public void Rename(long id, string name) => _db.CollectionRename(id, Clean(name));

    public void Delete(long id) => _db.CollectionDelete(id);

    public void Add(long collectionId, string title) => _db.CollectionAddGame(collectionId, KeyFor(title));

    public void Remove(long collectionId, string title) => _db.CollectionRemoveGame(collectionId, KeyFor(title));

    static string Clean(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new ArgumentException("A collection needs a name.");
        return name.Length > 60 ? name[..60] : name;
    }
}
