namespace Cogas.Models.Guides;

/// <summary>Works out which store listing a new guide was most likely written against.</summary>
public static class PlayedOnPicker
{
    /// <summary>
    /// The running session's listing, else the one last launched through Cogas, else
    /// the installed one, else the first. Keys are <see cref="GameEntry.Key"/>.
    /// </summary>
    public static GameEntry PickEntry(LibraryItem item, string? runningKey, string? lastLaunchedKey) =>
        item.Entries.FirstOrDefault(e => runningKey != null && e.Key == runningKey)
        ?? item.Entries.FirstOrDefault(e => lastLaunchedKey != null && e.Key == lastLaunchedKey)
        ?? item.Launchable
        ?? item.Entries[0];

    public static PlayedOn Pick(LibraryItem item, string? runningKey, string? lastLaunchedKey) =>
        For(PickEntry(item, runningKey, lastLaunchedKey));

    /// <summary>Store, store id and edition all come from the listing; the edition is its title as the store shows it.</summary>
    public static PlayedOn For(GameEntry entry) =>
        new(StoreKeys.Of(entry.Source), entry.SourceId, entry.Title);

    public static PlayedOn For(StoreListing listing, string? gameVersion = null) =>
        new(listing.Store, listing.Id, listing.Title, gameVersion);

    public static List<StoreListing> Listings(LibraryItem item) =>
        item.Entries.Select(e => new StoreListing(StoreKeys.Of(e.Source), e.SourceId, e.Title)).ToList();
}
