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
public sealed record SteamScreenshot(string Thumbnail, string Full);

public sealed record SteamAppDetails(
    int? CriticScore,
    string? CriticUrl,
    decimal? Price,
    string? Currency,
    int DiscountPercent,
    bool IsFree,
    IReadOnlyList<string> Genres,
    string? ReleaseDate,
    string? Name = null,
    string? HeaderImage = null,
    string ShortDescription = "",
    IReadOnlyList<string>? Developers = null,
    IReadOnlyList<string>? Publishers = null,
    IReadOnlyList<string>? Categories = null,
    IReadOnlyList<SteamScreenshot>? Screenshots = null,
    string RequirementsMinimum = "",
    int? RecommendationCount = null)
{
    public IReadOnlyList<string> Developers { get; init; } = Developers ?? Array.Empty<string>();
    public IReadOnlyList<string> Publishers { get; init; } = Publishers ?? Array.Empty<string>();
    public IReadOnlyList<string> Categories { get; init; } = Categories ?? Array.Empty<string>();
    public IReadOnlyList<SteamScreenshot> Screenshots { get; init; } = Screenshots ?? Array.Empty<SteamScreenshot>();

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
            Descriptions(data, "genres"),
            ParseReleaseDate(data),
            Text(data, "name"),
            Text(data, "header_image"),
            // Both of these arrive as markup — entities in the description, a whole
            // list in the requirements — and land straight in TextBlocks.
            HtmlText.ToPlainText(Text(data, "short_description")),
            Strings(data, "developers"),
            Strings(data, "publishers"),
            Descriptions(data, "categories"),
            ParseScreenshots(data),
            HtmlText.ToPlainText(Requirements(data)),
            Recommendations(data));
    }

    static string? Text(JsonElement data, string property) =>
        data.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String &&
        v.GetString() is { Length: > 0 } s
            ? s
            : null;

    static IReadOnlyList<string> Strings(JsonElement data, string property)
    {
        if (!data.TryGetProperty(property, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        var list = new List<string>();
        foreach (var item in arr.EnumerateArray())
            if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 } s)
                list.Add(s);
        return list;
    }

    /// <summary>Shared shape: genres and categories are both [{id, description}].</summary>
    static IReadOnlyList<string> Descriptions(JsonElement data, string property)
    {
        if (!data.TryGetProperty(property, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        var list = new List<string>();
        foreach (var item in arr.EnumerateArray())
            if (item.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String &&
                d.GetString() is { Length: > 0 } name)
                list.Add(name);
        return list;
    }

    static IReadOnlyList<SteamScreenshot> ParseScreenshots(JsonElement data)
    {
        if (!data.TryGetProperty("screenshots", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<SteamScreenshot>();

        var list = new List<SteamScreenshot>();
        foreach (var item in arr.EnumerateArray())
        {
            var thumb = Text(item, "path_thumbnail");
            if (thumb == null) continue;
            list.Add(new SteamScreenshot(thumb, Text(item, "path_full") ?? thumb));
        }
        return list;
    }

    static string? Requirements(JsonElement data) =>
        data.TryGetProperty("pc_requirements", out var r) && r.ValueKind == JsonValueKind.Object
            ? Text(r, "minimum")
            : null;

    static int? Recommendations(JsonElement data) =>
        data.TryGetProperty("recommendations", out var r) && r.ValueKind == JsonValueKind.Object &&
        r.TryGetProperty("total", out var t) && t.ValueKind == JsonValueKind.Number &&
        t.TryGetInt32(out var n) && n > 0
            ? n
            : null;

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

    static string? ParseReleaseDate(JsonElement data) =>
        data.TryGetProperty("release_date", out var r) && r.ValueKind == JsonValueKind.Object &&
        r.TryGetProperty("date", out var d) && d.ValueKind == JsonValueKind.String &&
        d.GetString() is { Length: > 0 } date
            ? date
            : null;
}
