namespace Cogas.Models;

/// <summary>
/// Best-available store page for a game entry: a direct page where the platform id
/// maps to one (Steam, GOG), otherwise the store's search for the title.
/// </summary>
public static class StoreLinks
{
    public static string? For(GameEntry entry)
    {
        var q = Uri.EscapeDataString(entry.Title);
        return entry.Source switch
        {
            GameSource.Steam => $"https://store.steampowered.com/app/{entry.SourceId}/",
            GameSource.Gog => $"https://www.gog.com/en/games?query={q}",
            GameSource.Epic => $"https://store.epicgames.com/en-US/browse?q={q}",
            GameSource.Ubisoft => $"https://store.ubisoft.com/search?q={q}",
            GameSource.BattleNet => $"https://us.shop.battle.net/en-us/search?q={q}",
            GameSource.Ea => $"https://www.ea.com/search?q={q}",
            GameSource.WindowsStore => $"https://www.microsoft.com/store/search/games?q={q}",
            _ => null,
        };
    }

    /// <summary>
    /// SteamDB's page for a Steam app — price history, depots, patch activity. Steam
    /// only, and only when the id really is an appid, since a title-derived id would
    /// produce a URL that resolves to the wrong game.
    /// </summary>
    public static string? SteamDbFor(GameEntry entry) =>
        entry.Source == GameSource.Steam &&
        entry.SourceId.Length > 0 &&
        entry.SourceId.All(char.IsAsciiDigit)
            ? $"https://steamdb.info/app/{entry.SourceId}/"
            : null;

    /// <summary>
    /// Asks the platform to install a game Cogas can see but that is not on disk.
    ///
    /// Cogas only asks; Steam owns the dialog, the disk choice and the download. Steam
    /// is the only platform here with a documented install URI, and it needs a real
    /// numeric appid — a title-derived id would open the installer for another game.
    /// </summary>
    public static string? InstallUriFor(GameEntry entry) =>
        IsSteamAppId(entry) ? $"steam://install/{entry.SourceId}" : null;

    /// <summary>The reverse of <see cref="InstallUriFor"/>; Steam confirms before acting.</summary>
    public static string? UninstallUriFor(GameEntry entry) =>
        IsSteamAppId(entry) ? $"steam://uninstall/{entry.SourceId}" : null;

    static bool IsSteamAppId(GameEntry entry) =>
        entry.Source == GameSource.Steam &&
        entry.SourceId.Length > 0 &&
        entry.SourceId.All(char.IsAsciiDigit);

    /// <summary>
    /// Opens the store page directly inside the store's native desktop application (Steam, Epic, GOG, etc.)
    /// </summary>
    public static string? ClientFor(GameEntry entry)
    {
        return entry.Source switch
        {
            GameSource.Steam => $"steam://store/{entry.SourceId}",
            GameSource.Gog => $"goggalaxy://openStoreProduct/{entry.SourceId}",
            GameSource.Epic => $"com.epicgames.launcher://store",
            GameSource.Ubisoft => $"uplay://store",
            GameSource.BattleNet => $"battlenet://",
            GameSource.Ea => $"origin://",
            // The Store resolves a package family name to its exact product page, so
            // installed games open on the real listing rather than a search.
            GameSource.WindowsStore => entry.SourceId.Contains('_')
                ? $"ms-windows-store://pdp/?PFN={entry.SourceId}"
                : $"ms-windows-store://search/?query={Uri.EscapeDataString(entry.Title)}",
            _ => null,
        };
    }
}
