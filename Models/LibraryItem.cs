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
}
