namespace Cogas.Models.Guides;

/// <summary>The store names written into guide files (format 2.4).</summary>
public static class StoreKeys
{
    public static string Of(GameSource source) => source switch
    {
        GameSource.Steam => "steam",
        GameSource.Epic => "epic",
        GameSource.Gog => "gog",
        GameSource.Ubisoft => "ubisoft",
        GameSource.BattleNet => "battlenet",
        GameSource.Ea => "ea",
        GameSource.WindowsStore => "msstore",
        _ => "custom",
    };

    public static GameSource? Source(string? key) => key switch
    {
        "steam" => GameSource.Steam,
        "epic" => GameSource.Epic,
        "gog" => GameSource.Gog,
        "ubisoft" => GameSource.Ubisoft,
        "battlenet" => GameSource.BattleNet,
        "ea" => GameSource.Ea,
        "msstore" => GameSource.WindowsStore,
        "custom" => GameSource.Custom,
        _ => null,
    };

    /// <summary>A key this version does not know is shown as written.</summary>
    public static string Display(string? key) => Source(key)?.DisplayName() ?? key ?? "";
}
