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

    /// <summary>Bright identity color — platform dots, badges, the sidebar spectrum.</summary>
    public static string DotColor(this GameSource s) => s switch
    {
        GameSource.Steam => "#66C0F4",
        GameSource.Epic => "#B9B9C7",
        GameSource.Gog => "#A66FE8",
        GameSource.Ubisoft => "#3E8EF7",
        GameSource.BattleNet => "#29A5E3",
        GameSource.Ea => "#FF6A5A",
        GameSource.Custom => "#7FBF6A",
        _ => "#888888",
    };

    /// <summary>Deep muted color for placeholder cover tiles when a game has no art.</summary>
    public static string TileColor(this GameSource s) => s switch
    {
        GameSource.Steam => "#1B2838",
        GameSource.Epic => "#2F2F38",
        GameSource.Gog => "#3D2260",
        GameSource.Ubisoft => "#0B3D6E",
        GameSource.BattleNet => "#123B5E",
        GameSource.Ea => "#5E1D1D",
        GameSource.Custom => "#2C4A26",
        _ => "#333333",
    };
}
