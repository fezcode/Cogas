namespace Cogas.Models;

/// <summary>
/// One game as one platform knows it. The same game owned on several platforms
/// produces several entries, which the library merges into a single LibraryItem.
/// </summary>
public sealed record GameEntry
{
    public required GameSource Source { get; init; }

    /// <summary>Platform-native id: Steam appid, Epic AppName, GOG product id, custom-game row id...</summary>
    public required string SourceId { get; init; }

    public required string Title { get; init; }

    public bool Installed { get; init; }

    public string? InstallDir { get; init; }

    public long? SizeBytes { get; init; }

    /// <summary>Protocol URI (steam://...) or an executable path; null when the platform offers no launch route.</summary>
    public string? LaunchUri { get; init; }

    /// <summary>Arguments, only meaningful when LaunchUri is an executable path.</summary>
    public string? LaunchArgs { get; init; }

    /// <summary>Remote http(s) URL or a local file path.</summary>
    public string? CoverUrl { get; init; }

    /// <summary>
    /// Minutes played, as this platform reports them; null when it reports none.
    ///
    /// Distinct from Cogas's own launch history, which spans every platform but only
    /// sees launches Cogas performed. This is the store's number, and covers only the
    /// store that gave it.
    /// </summary>
    public int? PlaytimeMinutes { get; init; }

    public int? Playtime2WeeksMinutes { get; init; }

    /// <summary>When this platform last saw the game played; null if never, or unknown.</summary>
    public DateTime? StoreLastPlayedUtc { get; init; }

    public string Key => $"{Source}:{SourceId}";
}
