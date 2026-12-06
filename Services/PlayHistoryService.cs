using System.Globalization;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>One game's play history, as far as Cogas can know it.</summary>
public sealed record PlayRecord(string TitleNorm, string Title, DateTime LastPlayedUtc, int LaunchCount);

/// <summary>
/// What Cogas has launched, and when.
///
/// Deliberately only records launches that went through Cogas — starting a game from
/// Steam, the Xbox app or a desktop shortcut is invisible to it, and inventing numbers
/// from elsewhere would make "recently played" quietly wrong. Because Cogas launches
/// every platform, this covers stores that expose no playtime API at all.
///
/// Keyed by normalized title, like collections and cover art, so history follows a
/// game across the stores it is found on.
/// </summary>
public sealed class PlayHistoryService
{
    readonly Db _db;

    public PlayHistoryService(Db db) => _db = db;

    /// <param name="entryKey">The store listing launched (<see cref="GameEntry.Key"/>), when known.</param>
    public void Record(string title, string? entryKey = null) =>
        _db.LaunchRecord(TitleNormalizer.Normalize(title), title, entryKey);

    /// <summary>The store listing a game was last launched through, or null.</summary>
    public string? LastEntryKey(string title) => _db.LaunchEntryKey(TitleNormalizer.Normalize(title));

    /// <summary>Most recently launched first.</summary>
    public List<PlayRecord> Recent(int limit = 200) => _db.LaunchHistory(limit)
        .Select(r => new PlayRecord(r.TitleNorm, r.Title, ParseUtc(r.LastLaunchUtc), r.LaunchCount))
        .ToList();

    /// <summary>Last-played time per normalized title, for sorting the library.</summary>
    public Dictionary<string, DateTime> LastPlayedByTitle() => _db.LaunchHistory(int.MaxValue)
        .ToDictionary(r => r.TitleNorm, r => ParseUtc(r.LastLaunchUtc), StringComparer.Ordinal);

    public void Clear() => _db.LaunchClear();

    static DateTime ParseUtc(string raw) =>
        DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var v)
            ? v.ToUniversalTime()
            : DateTime.MinValue;
}
