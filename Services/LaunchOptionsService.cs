using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// The launch parameters the user set, held in memory so a library of a thousand
/// games costs one query rather than one per tile.
/// </summary>
public sealed class LaunchOptionsService
{
    readonly Db _db;
    Dictionary<string, LaunchOptions> _byKey;

    public LaunchOptionsService(Db db)
    {
        _db = db;
        _byKey = db.LaunchOptionsAll();
    }

    public void Reload() => _byKey = _db.LaunchOptionsAll();

    /// <summary>Never null: a game with nothing set gets <see cref="LaunchOptions.None"/>.</summary>
    public LaunchOptions For(GameEntry entry) =>
        _byKey.TryGetValue(entry.Key, out var o) ? o : LaunchOptions.None;

    public bool Has(GameEntry entry) => _byKey.ContainsKey(entry.Key);

    /// <summary>Saves and updates the cache; blank on both fields removes the row.</summary>
    public void Set(GameEntry entry, LaunchOptions options)
    {
        var clean = options.Trimmed();
        _db.LaunchOptionsSet(entry.Source, entry.SourceId, clean);
        if (clean.IsEmpty) _byKey.Remove(entry.Key);
        else _byKey[entry.Key] = clean;
    }
}
