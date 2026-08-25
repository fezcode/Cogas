using System.Text.Json;

namespace Cogas.Models;

/// <summary>
/// What Steam's appdetails endpoint says about one app.
///
/// One request already carries the critic score, the price and the genres, so it is
/// parsed once into this and shared rather than fetched again per feature: the
/// storefront endpoints are undocumented and throttle hard.
/// </summary>
/// <remarks>
/// <c>Price</c> is in major units (pounds, dollars) after any discount, <c>Currency</c>
/// is the ISO code Steam reports, and <c>DiscountPercent</c> is 0 when not on sale.
/// </remarks>
public sealed record SteamAppDetails(
    int? CriticScore,
    string? CriticUrl,
    decimal? Price,
    string? Currency,
    int DiscountPercent,
    bool IsFree,
    IReadOnlyList<string> Genres,
    string? ReleaseDate)
{
    public static readonly SteamAppDetails Empty =
        new(null, null, null, null, 0, false, Array.Empty<string>(), null);

    /// <summary>
    /// Parses one appdetails response. Returns <see cref="Empty"/> for anything
    /// unexpected: a throttled or unknown app answers with success:false, and that is a
    /// normal outcome rather than an error worth throwing over.
    /// </summary>
    public static SteamAppDetails Parse(string json, string appId)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty(appId, out var app) ||
            !app.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True ||
            !app.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            return Empty;

        return new SteamAppDetails(
            ParseCritic(data, out var criticUrl),
            criticUrl,
            ParsePrice(data, out var currency, out var discount),
            currency,
            discount,
            data.TryGetProperty("is_free", out var free) && free.ValueKind == JsonValueKind.True,
            ParseGenres(data),
            ParseReleaseDate(data));
    }

    static int? ParseCritic(JsonElement data, out string? url)
    {
        url = null;
        if (!data.TryGetProperty("metacritic", out var mc) || mc.ValueKind != JsonValueKind.Object) return null;
        if (mc.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String) url = u.GetString();
        var score = mc.TryGetProperty("score", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
        return score > 0 ? score : null;
    }

    static decimal? ParsePrice(JsonElement data, out string? currency, out int discount)
    {
        currency = null;
        discount = 0;
        if (!data.TryGetProperty("price_overview", out var p) || p.ValueKind != JsonValueKind.Object) return null;

        if (p.TryGetProperty("currency", out var c) && c.ValueKind == JsonValueKind.String) currency = c.GetString();
        if (p.TryGetProperty("discount_percent", out var d) && d.ValueKind == JsonValueKind.Number)
            discount = d.GetInt32();

        // Steam sends money in minor units: 2999 is 29.99.
        if (!p.TryGetProperty("final", out var f) || f.ValueKind != JsonValueKind.Number) return null;
        return f.GetInt32() / 100m;
    }

    static IReadOnlyList<string> ParseGenres(JsonElement data)
    {
        if (!data.TryGetProperty("genres", out var g) || g.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        var list = new List<string>();
        foreach (var item in g.EnumerateArray())
            if (item.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String &&
                d.GetString() is { Length: > 0 } name)
                list.Add(name);
        return list;
    }

    static string? ParseReleaseDate(JsonElement data) =>
        data.TryGetProperty("release_date", out var r) && r.ValueKind == JsonValueKind.Object &&
        r.TryGetProperty("date", out var d) && d.ValueKind == JsonValueKind.String &&
        d.GetString() is { Length: > 0 } date
            ? date
            : null;
}
