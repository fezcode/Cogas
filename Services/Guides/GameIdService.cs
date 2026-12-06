using Cogas.Models;
using Cogas.Models.Guides;

namespace Cogas.Services.Guides;

/// <summary>
/// Turns a library game into its one id (format 2.1). A game is only ever resolved
/// when a guide is first written for it, never for the whole library, and what is
/// learned is remembered per store listing so the next look costs nothing.
/// </summary>
public sealed class GameIdService
{
    static readonly TimeSpan RetryAfter = TimeSpan.FromDays(7);

    readonly Db _db;
    readonly IWikidataGames _wikidata;
    readonly Func<DateTime> _now;

    public GameIdService(Db db, IWikidataGames wikidata, Func<DateTime>? now = null)
    {
        _db = db;
        _wikidata = wikidata;
        _now = now ?? (() => DateTime.UtcNow);
    }

    /// <summary>The id already on record for any of this game's listings; a Wikidata id wins over a local one.</summary>
    // The Guides page asks about every library game each time its list is rebuilt, which
    // is on every letter typed into its filter. Answers are kept; only this class writes them.
    readonly Dictionary<string, (string GameId, DateTime ResolvedUtc)?> _rows = new(StringComparer.Ordinal);

    (string GameId, DateTime ResolvedUtc)? Row(string entryKey)
    {
        lock (_rows)
        {
            if (!_rows.TryGetValue(entryKey, out var row)) _rows[entryKey] = row = _db.GameIdGet(entryKey);
            return row;
        }
    }

    public GameId? Known(LibraryItem item)
    {
        GameId? local = null;
        foreach (var entry in item.Entries)
        {
            if (Row(entry.Key) is not { } row || GameId.Parse(row.GameId) is not { } id) continue;
            if (!id.IsLocal) return id;
            local ??= id;
        }
        return local;
    }

    public async Task<GameId> ResolveAsync(LibraryItem item, CancellationToken ct = default)
    {
        if (Known(item) is { } known) return known;

        var (match, failed) = await AskAsync(item, ct).ConfigureAwait(false);
        if (match != null)
        {
            Remember(item, match, _now());
            return match;
        }

        // Nothing found. If Wikidata could not even be asked, leave the door open for
        // an immediate retry rather than waiting out the week.
        var local = GameId.NewLocal();
        Remember(item, local, failed ? DateTime.MinValue : _now());
        return local;
    }

    /// <summary>
    /// Tries again for a game still on a local id, at most once a week. Returns the
    /// Wikidata id when it now has one, else null.
    /// </summary>
    public async Task<GameId?> RetryLocalAsync(LibraryItem item, CancellationToken ct = default)
    {
        var rows = item.Entries.Select(e => Row(e.Key)).Where(r => r != null).Select(r => r!.Value).ToList();
        if (rows.Count == 0) return null;
        if (rows.Any(r => GameId.Parse(r.GameId) is { IsLocal: false })) return null;
        if (_now() - rows.Max(r => r.ResolvedUtc) < RetryAfter) return null;

        var local = GameId.Parse(rows[0].GameId);
        var (match, failed) = await AskAsync(item, ct).ConfigureAwait(false);
        if (match != null)
        {
            Remember(item, match, _now());
            return match;
        }
        if (!failed && local != null) Remember(item, local, _now());
        return null;
    }

    async Task<(GameId? Match, bool Failed)> AskAsync(LibraryItem item, CancellationToken ct)
    {
        var failed = false;

        // Only Steam's ids are what Wikidata records. Its GOG property (P2725) holds store
        // slugs such as game/doom_1993, not the product number GOG Galaxy reports, and
        // Cogas's ids for Epic (the launcher's AppName) and the Microsoft Store (a package
        // family name) are not recorded at all. Those games are matched by title.
        foreach (var entry in item.Entries)
        {
            var property = entry.Source switch
            {
                GameSource.Steam => WikidataClient.SteamAppId,
                _ => null,
            };
            if (property == null) continue;

            var byId = await _wikidata.ByStoreIdAsync(property, entry.SourceId, ct).ConfigureAwait(false);
            if (byId.Outcome == LookupOutcome.Found) return (GameId.Wikidata(byId.Id!), false);
            failed |= byId.Outcome == LookupOutcome.Failed;
        }

        var byTitle = await _wikidata.ByTitleAsync(item.Title, ct).ConfigureAwait(false);
        if (byTitle.Outcome == LookupOutcome.Found) return (GameId.Wikidata(byTitle.Id!), false);
        failed |= byTitle.Outcome == LookupOutcome.Failed;
        return (null, failed);
    }

    /// <summary>Records an id the user chose ("Wrong game?"), or one read from the vault.</summary>
    public void Remember(LibraryItem item, GameId id) => Remember(item, id, _now());

    void Remember(LibraryItem item, GameId id, DateTime when)
    {
        foreach (var entry in item.Entries)
        {
            _db.GameIdSet(entry.Key, id.Value, when);
            lock (_rows) _rows[entry.Key] = (id.Value, when);
        }
    }

    public void Forget(LibraryItem item)
    {
        foreach (var entry in item.Entries)
        {
            _db.GameIdRemove(entry.Key);
            lock (_rows) _rows[entry.Key] = null;
        }
    }
}
