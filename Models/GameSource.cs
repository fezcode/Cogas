namespace Cogas.Models;

public enum GameSource
{
    Steam,
    Epic,
    Gog,
    Ubisoft,
    BattleNet,
    Ea,
    Custom,
}

public static class GameSourceInfo
{
    public static string DisplayName(this GameSource s) => s switch
    {
        GameSource.Steam => "Steam",
        GameSource.Epic => "Epic",
        GameSource.Gog => "GOG",
        GameSource.Ubisoft => "Ubisoft",
        GameSource.BattleNet => "Battle.net",
        GameSource.Ea => "EA",
        GameSource.Custom => "Custom",
        _ => s.ToString(),
    };

    /// <summary>Accent color used for placeholder tiles when a game has no cover art.</summary>
    public static string Accent(this GameSource s) => s switch
    {
        GameSource.Steam => "#1B2838",
        GameSource.Epic => "#2F2F38",
        GameSource.Gog => "#5C2D91",
        GameSource.Ubisoft => "#0B5394",
        GameSource.BattleNet => "#14477A",
        GameSource.Ea => "#8C1D1D",
        GameSource.Custom => "#3D6B35",
        _ => "#333333",
    };
}
