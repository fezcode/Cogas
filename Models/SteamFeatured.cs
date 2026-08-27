using System.Text.Json;

namespace Cogas.Models;

/// <summary>One capsule from Steam's featuredcategories endpoint.</summary>
/// <remarks>Prices are in major units after any discount, like everywhere else in
/// the models; Steam sends them in minor units and they are converted on parse.</remarks>
public sealed record SteamFeaturedItem(
    string AppId,
    string Name,
    decimal? Price,
    decimal? OriginalPrice,
    string? Currency,
    int DiscountPercent,
    string? Capsule);

/// <summary>
/// What Steam's storefront is promoting right now: the same three shelves the store's
/// front page shows. One request carries all of them, so the sections are parsed
/// together and cached together.
/// </summary>
public sealed record SteamFeatured(
    IReadOnlyList<SteamFeaturedItem> TopSellers,
    IReadOnlyList<SteamFeaturedItem> Specials,
    IReadOnlyList<SteamFeaturedItem> NewReleases)
{
    public static readonly SteamFeatured Empty = new(
        Array.Empty<SteamFeaturedItem>(),
        Array.Empty<SteamFeaturedItem>(),
        Array.Empty<SteamFeaturedItem>());

    public bool Any => TopSellers.Count > 0 || Specials.Count > 0 || NewReleases.Count > 0;

    /// <summary>Parses one featuredcategories response; anything malformed yields
    /// <see cref="Empty"/> rather than throwing — a missing shelf is a Steam mood,
    /// not an error.</summary>
    public static SteamFeatured Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return Empty;

        return new SteamFeatured(
            Section(root, "top_sellers"),
            Section(root, "specials"),
            Section(root, "new_releases"));
    }

    static IReadOnlyList<SteamFeaturedItem> Section(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var section) || section.ValueKind != JsonValueKind.Object ||
            !section.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return Array.Empty<SteamFeaturedItem>();

        var list = new List<SteamFeaturedItem>();
        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number) continue;
            var title = Text(item, "name");
            if (title == null) continue;

            list.Add(new SteamFeaturedItem(
                id.GetRawText(),
                title,
                Minor(item, "final_price"),
                Minor(item, "original_price"),
                Text(item, "currency"),
                item.TryGetProperty("discount_percent", out var d) && d.ValueKind == JsonValueKind.Number &&
                d.TryGetInt32(out var pct) && pct > 0
                    ? pct
                    : 0,
                Text(item, "small_capsule_image") ?? Text(item, "large_capsule_image") ??
                Text(item, "header_image")));
        }
        return list;
    }

    static decimal? Minor(JsonElement item, string property) =>
        item.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.Number &&
        v.TryGetInt64(out var minor) && minor > 0
            ? minor / 100m
            : null;

    static string? Text(JsonElement el, string property) =>
        el.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String &&
        v.GetString() is { Length: > 0 } s
            ? s
            : null;
}
