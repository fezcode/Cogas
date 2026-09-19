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

    /// <summary>
    /// Folds Steam's own categories into Cogas collections.
    ///
    /// Additive and idempotent: an existing collection of the same name is reused
    /// rather than duplicated, memberships already present are left alone, and nothing
    /// is ever removed. Re-running after adding a game in Steam simply picks it up.
    ///
    /// Steam files games by appid while collections key on normalized title, so a game
    /// Cogas has not scanned yet is skipped — it has no title to key on.
    ///
    /// Returns the memberships this run actually created. Re-importing is the common
    /// case, so what is already filed is read once up front: nothing is rewritten, and
    /// the count means "new" rather than "seen".
    /// </summary>
    public int ImportSteamCategories(
        IReadOnlyDictionary<string, List<string>> categories,
        IEnumerable<(string AppId, string Title)> steamGames)
    {
        var titleByAppId = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (appId, title) in steamGames) titleByAppId[appId] = title;

        var existing = All().ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase);
        var filed = Memberships();
        var fresh = new List<(long CollectionId, string TitleNorm)>();

        foreach (var (name, appIds) in categories)
        {
            var titles = appIds
                .Where(titleByAppId.ContainsKey)
                .Select(id => titleByAppId[id])
                .ToList();
            if (titles.Count == 0) continue;

            if (!existing.TryGetValue(name, out var id))
            {
                id = Create(name).Id;
                existing[name] = id;
            }

            if (!filed.TryGetValue(id, out var already))
                filed[id] = already = new HashSet<string>(StringComparer.Ordinal);

            // Add() to the set as well as the list: two appids can normalize to one
            // title, and the second is already accounted for by the time it arrives.
            foreach (var title in titles)
                if (already.Add(KeyFor(title)))
                    fresh.Add((id, KeyFor(title)));
        }

        _db.CollectionAddGames(fresh);
        return fresh.Count;
    }

    static string Clean(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) throw new ArgumentException("A collection needs a name.");
        return name.Length > 60 ? name[..60] : name;
    }
}
