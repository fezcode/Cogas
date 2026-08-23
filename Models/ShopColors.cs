namespace Cogas.Models;

/// <summary>Identity colors for shops as ITAD names them; unknown shops get neutral gray.</summary>
public static class ShopColors
{
    static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Steam"] = "#66C0F4",
        ["GOG"] = "#A66FE8",
        ["Epic Game Store"] = "#B9B9C7",
        ["Epic Games Store"] = "#B9B9C7",
        ["Ubisoft Store"] = "#3E8EF7",
        ["Ubisoft"] = "#3E8EF7",
        ["Battle.net"] = "#29A5E3",
        ["Blizzard"] = "#29A5E3",
        ["EA Store"] = "#FF6A5A",
        ["EA app"] = "#FF6A5A",
        ["Origin"] = "#FF6A5A",
    };

    public static string For(string shopName) =>
        Map.TryGetValue(shopName, out var hex) ? hex : "#8A8A94";
}
