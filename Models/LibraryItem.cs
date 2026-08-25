namespace Cogas.Models;

/// <summary>One game in the unified library, possibly known to several platforms.</summary>
public sealed class LibraryItem
{
    public required string Title { get; init; }

    /// <summary>Ordered installed-first; never empty.</summary>
    public required List<GameEntry> Entries { get; init; }

    public bool Installed => Entries.Any(e => e.Installed);

    public GameEntry? Launchable => Entries.FirstOrDefault(e => e.Installed && e.LaunchUri != null);

    public string? CoverUrl => Entries.Select(e => e.CoverUrl).FirstOrDefault(c => c != null);

    public IEnumerable<GameSource> Sources => Entries.Select(e => e.Source).Distinct();

    /// <summary>
    /// The largest playtime any platform reports for this game, or null if none do.
    ///
    /// Max rather than sum: the same game owned on two stores has been played on each
    /// of them separately, and adding those together would invent hours nobody played.
    /// </summary>
    public int? PlaytimeMinutes => Entries
        .Select(e => e.PlaytimeMinutes)
        .Where(m => m != null)
        .DefaultIfEmpty(null)
        .Max();

    /// <summary>The most recent store-reported play, across platforms.</summary>
    public DateTime? StoreLastPlayedUtc => Entries
        .Select(e => e.StoreLastPlayedUtc)
        .Where(d => d != null)
        .DefaultIfEmpty(null)
        .Max();

    /// <summary>Whether any platform actually told us a playtime, even if it is zero.</summary>
    public bool HasStorePlaytime => Entries.Any(e => e.PlaytimeMinutes != null);
}
