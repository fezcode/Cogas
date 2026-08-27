using System.Text.Json;

namespace Cogas.Models;

/// <summary>One entry of Epic's weekly giveaway: free right now, or announced next.</summary>
public sealed record EpicFreeGame(
    string Title,
    string? Url,
    string? ImageUrl,
    bool FreeNow,
    DateTime? StartUtc,
    DateTime? EndUtc);

/// <summary>
/// Epic's freeGamesPromotions feed. The catalogue mixes three kinds of element —
/// currently free, announced for next week, and plain discounts that share the
/// promotion machinery — so parsing is mostly telling those apart: an element only
/// counts as free when its discount setting says the price goes to zero.
/// </summary>
public static class EpicFreeGames
{
    public static List<EpicFreeGame> Parse(string json)
    {
        var result = new List<EpicFreeGame>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("Catalog", out var catalog) ||
            !catalog.TryGetProperty("searchStore", out var store) ||
            !store.TryGetProperty("elements", out var elements) ||
            elements.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var el in elements.EnumerateArray())
        {
            var title = Text(el, "title");
            if (title == null) continue;

            var (freeNow, start, end) = Promotion(el);
            if (!freeNow && start == null) continue;

            result.Add(new EpicFreeGame(title, PageUrl(el), Image(el), freeNow, start, end));
        }

        // Free-this-week first, then the announcements in the order they start.
        return result
            .OrderByDescending(g => g.FreeNow)
            .ThenBy(g => g.StartUtc ?? DateTime.MaxValue)
            .ToList();
    }

    static (bool FreeNow, DateTime? StartUtc, DateTime? EndUtc) Promotion(JsonElement el)
    {
        if (!el.TryGetProperty("promotions", out var promos) || promos.ValueKind != JsonValueKind.Object)
            return (false, null, null);

        // Currently free: a running zero-price offer, confirmed by the price block —
        // "discountPercentage: 0" is Epic for "pays nothing".
        if (FirstOffer(promos, "promotionalOffers") is { } current &&
            el.TryGetProperty("price", out var price) &&
            price.TryGetProperty("totalPrice", out var total) &&
            total.TryGetProperty("discountPrice", out var dp) &&
            dp.ValueKind == JsonValueKind.Number && dp.GetInt64() == 0)
            return (true, null, current.EndUtc);

        if (FirstOffer(promos, "upcomingPromotionalOffers") is { } upcoming)
            return (false, upcoming.StartUtc, upcoming.EndUtc);

        return (false, null, null);
    }

    static (DateTime? StartUtc, DateTime? EndUtc)? FirstOffer(JsonElement promos, string property)
    {
        if (!promos.TryGetProperty(property, out var outer) || outer.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var group in outer.EnumerateArray())
        {
            if (!group.TryGetProperty("promotionalOffers", out var inner) ||
                inner.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var offer in inner.EnumerateArray())
            {
                // A discount that does not reach zero is a sale, not a giveaway.
                if (offer.TryGetProperty("discountSetting", out var ds) &&
                    ds.TryGetProperty("discountPercentage", out var pct) &&
                    pct.ValueKind == JsonValueKind.Number && pct.GetInt32() != 0)
                    continue;
                return (Date(offer, "startDate"), Date(offer, "endDate"));
            }
        }
        return null;
    }

    static string? PageUrl(JsonElement el)
    {
        string? slug = null;
        if (el.TryGetProperty("catalogNs", out var ns) &&
            ns.TryGetProperty("mappings", out var mappings) && mappings.ValueKind == JsonValueKind.Array)
            foreach (var m in mappings.EnumerateArray())
                if (Text(m, "pageSlug") is { } s &&
                    string.Equals(Text(m, "pageType"), "productHome", StringComparison.OrdinalIgnoreCase))
                {
                    slug = s;
                    break;
                }

        slug ??= Text(el, "productSlug")?.Replace("/home", "", StringComparison.OrdinalIgnoreCase)
                 ?? Text(el, "urlSlug");
        return slug == null ? null : $"https://store.epicgames.com/en-US/p/{slug}";
    }

    static string? Image(JsonElement el)
    {
        if (!el.TryGetProperty("keyImages", out var images) || images.ValueKind != JsonValueKind.Array)
            return null;

        string? any = null;
        foreach (var img in images.EnumerateArray())
        {
            var url = Text(img, "url");
            if (url == null) continue;
            var type = Text(img, "type");
            if (string.Equals(type, "OfferImageWide", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(type, "DieselStoreFrontWide", StringComparison.OrdinalIgnoreCase))
                return url;
            any ??= url;
        }
        return any;
    }

    static DateTime? Date(JsonElement el, string property) =>
        el.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String &&
        DateTime.TryParse(v.GetString(), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal, out var d)
            ? d
            : null;

    static string? Text(JsonElement el, string property) =>
        el.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String &&
        v.GetString() is { Length: > 0 } s
            ? s
            : null;
}
