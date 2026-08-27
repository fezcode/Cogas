using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cogas.Models;

/// <summary>One of Steam's user-applied tags — "Roguelike", "Souls-like" and kin.
/// Distinct from genres and categories, which are publisher- and Steam-assigned.</summary>
public sealed record SteamTag(int Id, string Name)
{
    /// <summary>Parses the tagdata/populartags list: ~450 entries of {tagid, name}.</summary>
    public static List<SteamTag> ParsePopular(string json)
    {
        var result = new List<SteamTag>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var tag in doc.RootElement.EnumerateArray())
        {
            if (!tag.TryGetProperty("tagid", out var id) || id.ValueKind != JsonValueKind.Number ||
                !id.TryGetInt32(out var tagId))
                continue;
            if (!tag.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String ||
                n.GetString() is not { Length: > 0 } name)
                continue;
            result.Add(new SteamTag(tagId, name));
        }
        return result;
    }

    /// <summary>
    /// Pulls the weight-ordered tagids for one app out of an IStoreBrowseService
    /// GetItems response — the strongest tags come first, as the store page shows them.
    /// </summary>
    public static List<int> ParseAppTagIds(string json)
    {
        var result = new List<int>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp) ||
            !resp.TryGetProperty("store_items", out var items) ||
            items.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("tagids", out var ids) || ids.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var id in ids.EnumerateArray())
                if (id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var v))
                    result.Add(v);
            break; // one app per request
        }
        return result;
    }
}

/// <summary>One row of a browse-by-tag result.</summary>
/// <remarks><c>PriceText</c> is Steam's own rendering ("$14.99", "Free") — the HTML
/// carries no currency code, so the display string is taken as-is rather than
/// reformatted through <see cref="Money"/>.</remarks>
public sealed record SteamTagRow(
    string AppId,
    string Name,
    string? Thumbnail,
    string PriceText,
    int DiscountPercent);

/// <summary>
/// Browsing the storefront by tag. The search API proper cannot filter on tags; the
/// infinite-scroll endpoint can, but answers with rendered HTML rows inside a JSON
/// wrapper — so this is the one place Cogas parses markup, leaning only on the data
/// attributes and class names the store's own scripts depend on.
/// </summary>
public static class SteamTagSearch
{
    static readonly Regex RowPattern = new(
        "<a [^>]*data-ds-appid=\"(\\d+)\"(.*?)</a>",
        RegexOptions.Singleline | RegexOptions.Compiled);

    static readonly Regex TitlePattern = new(
        "<span class=\"title\">(.*?)</span>", RegexOptions.Singleline | RegexOptions.Compiled);

    static readonly Regex CapsulePattern = new(
        "<img src=\"([^\"]+)\"", RegexOptions.Compiled);

    static readonly Regex PricePattern = new(
        "discount_final_price[^>]*>([^<]*)<", RegexOptions.Compiled);

    static readonly Regex DiscountPattern = new(
        "discount_pct[^>]*>\\s*-(\\d+)%", RegexOptions.Compiled);

    /// <summary>Parses one infinite-search response. Returns the rows and how many
    /// games carry the tag in total, so the status line can be honest about a cap.</summary>
    public static (List<SteamTagRow> Rows, int TotalCount) Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("results_html", out var htmlEl) || htmlEl.ValueKind != JsonValueKind.String)
            return (new List<SteamTagRow>(), 0);

        var total = root.TryGetProperty("total_count", out var t) && t.ValueKind == JsonValueKind.Number &&
                    t.TryGetInt32(out var n)
            ? n
            : 0;

        return (ParseRows(htmlEl.GetString() ?? ""), total);
    }

    static List<SteamTagRow> ParseRows(string html)
    {
        var rows = new List<SteamTagRow>();
        foreach (Match row in RowPattern.Matches(html))
        {
            var body = row.Groups[2].Value;
            var title = TitlePattern.Match(body);
            if (!title.Success) continue;
            var name = WebUtility.HtmlDecode(title.Groups[1].Value).Trim();
            if (name.Length == 0) continue;

            var capsule = CapsulePattern.Match(body);
            var price = PricePattern.Match(body);
            var discount = DiscountPattern.Match(body);

            rows.Add(new SteamTagRow(
                row.Groups[1].Value,
                name,
                capsule.Success ? WebUtility.HtmlDecode(capsule.Groups[1].Value) : null,
                price.Success ? WebUtility.HtmlDecode(price.Groups[1].Value).Trim() : "",
                discount.Success && int.TryParse(discount.Groups[1].Value, out var pct) ? pct : 0));
        }
        return rows;
    }
}
