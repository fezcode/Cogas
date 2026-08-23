namespace Cogas.Models;

public enum GameSource
{
    Steam,
    Epic,
    Gog,
    Ubisoft,
    BattleNet,
    Ea,
    WindowsStore,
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
        // Short enough to fit a badge or chip; the platform covers Microsoft Store
        // games generally, but "Xbox" is what people call it and what its mark shows.
        GameSource.WindowsStore => "Xbox",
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
        GameSource.WindowsStore => "#107C10",
        GameSource.Custom => "#7FBF6A",
        _ => "#888888",
    };

    /// <summary>Deep muted color for placeholder cover tiles when a game has no art.</summary>
    public static string TileColor(this GameSource s) => s switch
    {
        GameSource.Steam => "#1A324A",
        GameSource.Epic => "#2A2A3A",
        GameSource.Gog => "#2E1C44",
        GameSource.Ubisoft => "#10284A",
        GameSource.BattleNet => "#123048",
        GameSource.Ea => "#401814",
        GameSource.WindowsStore => "#0E3B18",
        GameSource.Custom => "#1C3618",
        _ => "#2A2A2A",
    };
}
