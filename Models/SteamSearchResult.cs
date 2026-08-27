using System.Text.Json;

namespace Cogas.Models;

/// <summary>
/// One row from Steam's storesearch endpoint.
///
/// The row carries enough to render a result list on its own — name, thumbnail,
/// price and metascore — so browsing search results costs one request rather than
/// one per row.
/// </summary>
public sealed record SteamSearchResult(
    string AppId,
    string Name,
    string? Thumbnail,
    decimal? Price,
    string? Currency,
    int DiscountPercent,
    int? Metascore)
{
    public static List<SteamSearchResult> Parse(string json)
    {
        var result = new List<SteamSearchResult>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var item in items.EnumerateArray())
        {
            // Bundles and subscriptions come back alongside apps but have no appid
            // that appdetails will answer for, so they are skipped.
            if (item.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String &&
                !string.Equals(type.GetString(), "app", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!item.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number) continue;
            var name = item.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String
                ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(name)) continue;

            result.Add(new SteamSearchResult(
                id.GetRawText(),
                name,
                Text(item, "tiny_image"),
                ParsePrice(item, out var currency, out var discount),
                currency,
                discount,
                ParseMetascore(item)));
        }
        return result;
    }

    static decimal? ParsePrice(JsonElement item, out string? currency, out int discount)
    {
        currency = null;
        discount = 0;
        if (!item.TryGetProperty("price", out var p) || p.ValueKind != JsonValueKind.Object) return null;

        currency = Text(p, "currency");
        if (!p.TryGetProperty("final", out var f) || f.ValueKind != JsonValueKind.Number) return null;

        // Minor units, as everywhere else in Steam's payloads.
        var final = f.GetInt32() / 100m;
        if (p.TryGetProperty("initial", out var i) && i.ValueKind == JsonValueKind.Number)
        {
            var initial = i.GetInt32() / 100m;
            if (initial > final && initial > 0)
                discount = (int)Math.Round((initial - final) / initial * 100);
        }
        return final;
    }

    /// <summary>Sent as a string here, unlike the number appdetails returns.</summary>
    static int? ParseMetascore(JsonElement item) =>
        item.TryGetProperty("metascore", out var m) && m.ValueKind == JsonValueKind.String &&
        int.TryParse(m.GetString(), out var v) && v > 0
            ? v
            : null;

    static string? Text(JsonElement el, string property) =>
        el.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String &&
        v.GetString() is { Length: > 0 } s
            ? s
            : null;
}
