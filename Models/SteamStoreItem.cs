using System.Text.Json;

namespace Cogas.Models;

/// <summary>
/// One app as IStoreBrowseService/GetItems describes it: enough to render a list
/// row — name, price as Steam formats it, discount, release date, header image —
/// and the endpoint answers for many apps in one keyless request. That makes it the
/// right source for the account's whole wishlist, where appdetails would cost one
/// throttled call per game.
/// </summary>
/// <remarks><c>PriceText</c> is Steam's own rendering ("$14.99", "Free"); the response
/// carries no currency code, so the string is shown as-is, like <see cref="SteamTagRow"/>.
/// It is empty for an app that is visible but cannot be bought (delisted, not yet
/// on sale).</remarks>
public sealed record SteamStoreItem(
    string AppId,
    string Name,
    bool IsFree,
    string PriceText,
    int DiscountPercent,
    DateTime? ReleaseUtc,
    bool IsComingSoon,
    string? HeaderImage)
{
    const string AssetBase = "https://shared.cloudflare.steamstatic.com/store_item_assets/";

    /// <summary>
    /// Parses a GetItems response. Apps Steam could not answer for — delisted,
    /// region-locked, or a bogus id — are left out; a caller that cares compares
    /// against what it asked for.
    /// </summary>
    public static List<SteamStoreItem> Parse(string json)
    {
        var result = new List<SteamStoreItem>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp) ||
            !resp.TryGetProperty("store_items", out var items) ||
            items.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var item in items.EnumerateArray())
        {
            // success is 1 for an answer, an EResult code otherwise (15 = no such app).
            if (item.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.Number &&
                ok.TryGetInt32(out var code) && code != 1)
                continue;
            if (!item.TryGetProperty("appid", out var id) || id.ValueKind != JsonValueKind.Number ||
                !id.TryGetInt64(out var appId) || appId <= 0)
                continue;
            var name = Text(item, "name");
            if (name == null) continue;

            var isFree = Flag(item, "is_free");
            var priceText = "";
            var discount = 0;
            if (item.TryGetProperty("best_purchase_option", out var buy) && buy.ValueKind == JsonValueKind.Object)
            {
                priceText = Text(buy, "formatted_final_price") ?? "";
                if (buy.TryGetProperty("discount_pct", out var pct) && pct.ValueKind == JsonValueKind.Number &&
                    pct.TryGetInt32(out var v) && v > 0)
                    discount = v;
            }
            if (isFree && priceText.Length == 0) priceText = "Free";

            DateTime? release = null;
            var comingSoon = false;
            if (item.TryGetProperty("release", out var rel) && rel.ValueKind == JsonValueKind.Object)
            {
                if (rel.TryGetProperty("steam_release_date", out var d) && d.ValueKind == JsonValueKind.Number &&
                    d.TryGetInt64(out var unix) && unix > 0)
                    release = DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;
                comingSoon = Flag(rel, "is_coming_soon");
            }

            result.Add(new SteamStoreItem(
                appId.ToString(), name, isFree, priceText, discount, release, comingSoon, HeaderUrl(item)));
        }
        return result;
    }

    /// <summary>The header image, built from the asset template Steam sends rather
    /// than a guessed CDN path, so a re-hosted or re-hashed asset still resolves.</summary>
    static string? HeaderUrl(JsonElement item)
    {
        if (!item.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Object) return null;
        var format = Text(assets, "asset_url_format");
        var header = Text(assets, "header");
        if (format == null || header == null) return null;
        return AssetBase + format.Replace("${FILENAME}", header);
    }

    static bool Flag(JsonElement el, string property) =>
        el.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.True;

    static string? Text(JsonElement el, string property) =>
        el.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String &&
        v.GetString() is { Length: > 0 } s
            ? s
            : null;
}
