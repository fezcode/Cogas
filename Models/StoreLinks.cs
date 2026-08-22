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
            _ => null,
        };
    }
}
