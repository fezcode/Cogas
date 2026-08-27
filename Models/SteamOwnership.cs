namespace Cogas.Models;

/// <summary>
/// What the library knows about a Steam app the store is showing: nothing, owned on
/// the account, or actually on this disk. Drives which action the store page offers —
/// play, install, or buy.
/// </summary>
public enum SteamOwnership
{
    NotOwned,
    Owned,
    Installed,
}
