using System.Net;
using System.Text;
using System.Text.Json;

namespace Cogas.Services;

/// <summary>Thrown for user-fixable ITAD problems; the message is shown as-is in the status bar.</summary>
public sealed class ItadException : Exception
{
    public ItadException(string message) : base(message) { }
}

/// <summary>IsThereAnyDeal v2 API: search, per-store prices, deals feed.</summary>
public sealed class ItadClient
{
    const string BaseUrl = "https://api.isthereanydeal.com";

    readonly SettingsService _settings;

    public ItadClient(SettingsService settings) => _settings = settings;

    public bool HasKey => !string.IsNullOrWhiteSpace(_settings.ItadKey);

    string Key => _settings.ItadKey is { Length: > 0 } k
        ? k
        : throw new ItadException("Set your IsThereAnyDeal API key in Settings (free at isthereanydeal.com/apps).");

    string Country => _settings.Country;

    public sealed record SearchResult(string Id, string? Slug, string Title);
    public sealed record PriceDeal(string Shop, decimal Price, decimal Regular, int Cut, string Currency, string? Url);
    public sealed record GamePrices(string Id, decimal? HistoryLow, List<PriceDeal> Deals);
    public sealed record Deal(string GameId, string Title, string Shop, decimal Price, decimal Regular, int Cut, string Currency, string? Url);

    public async Task<List<SearchResult>> SearchAsync(string title, int results = 20)
    {
        var json = await GetAsync($"/games/search/v1?key={Key}&title={Uri.EscapeDataString(title)}&results={results}")
            .ConfigureAwait(false);
        return ParseSearch(json);
    }

    public async Task<List<GamePrices>> PricesAsync(IEnumerable<string> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0) return new();
        using var content = new StringContent(JsonSerializer.Serialize(idList), Encoding.UTF8, "application/json");
        using var resp = await Http.Client
            .PostAsync($"{BaseUrl}/games/prices/v3?key={Key}&country={Country}", content)
            .ConfigureAwait(false);
        var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        ThrowIfError(resp.StatusCode, resp.IsSuccessStatusCode);
        return ParsePrices(json);
    }

    public async Task<(List<Deal> Deals, bool HasMore, int NextOffset)> DealsAsync(int offset = 0, int limit = 40)
    {
        var json = await GetAsync($"/deals/v2?key={Key}&country={Country}&offset={offset}&limit={limit}")
            .ConfigureAwait(false);
        return ParseDeals(json);
    }

    async Task<string> GetAsync(string pathAndQuery)
    {
        using var resp = await Http.Client.GetAsync(BaseUrl + pathAndQuery).ConfigureAwait(false);
        var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        ThrowIfError(resp.StatusCode, resp.IsSuccessStatusCode);
        return json;
    }

    static void ThrowIfError(HttpStatusCode status, bool success)
    {
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new ItadException("IsThereAnyDeal rejected the API key — check it in Settings.");
        if (!success)
            throw new ItadException($"IsThereAnyDeal request failed ({(int)status}). Try again in a moment.");
    }

    // ---- parsing (static so tests can feed canned JSON) ----

    public static List<SearchResult> ParseSearch(string json)
    {
        var result = new List<SearchResult>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;
        foreach (var g in doc.RootElement.EnumerateArray())
        {
            var id = StrProp(g, "id");
            var title = StrProp(g, "title");
            if (id == null || title == null) continue;
            result.Add(new SearchResult(id, StrProp(g, "slug"), title));
        }
        return result;
    }

    public static List<GamePrices> ParsePrices(string json)
    {
        var result = new List<GamePrices>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var g in doc.RootElement.EnumerateArray())
        {
            var id = StrProp(g, "id");
            if (id == null) continue;

            decimal? low = null;
            if (g.TryGetProperty("historyLow", out var hl) && hl.ValueKind == JsonValueKind.Object)
                low = Amount(hl, "all");

            var deals = new List<PriceDeal>();
            if (g.TryGetProperty("deals", out var ds) && ds.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in ds.EnumerateArray())
                {
                    var price = Amount(d, "price");
                    if (price == null) continue;
                    deals.Add(new PriceDeal(
                        ShopName(d),
                        price.Value,
                        Amount(d, "regular") ?? price.Value,
                        IntProp(d, "cut") ?? 0,
                        Currency(d),
                        StrProp(d, "url")));
                }
            }
            result.Add(new GamePrices(id, low, deals.OrderBy(x => x.Price).ToList()));
        }
        return result;
    }

    public static (List<Deal> Deals, bool HasMore, int NextOffset) ParseDeals(string json)
    {
        var deals = new List<Deal>();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return (deals, false, 0);

        if (root.TryGetProperty("list", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                var id = StrProp(item, "id");
                var title = StrProp(item, "title");
                if (id == null || title == null) continue;
                if (!item.TryGetProperty("deal", out var d) || d.ValueKind != JsonValueKind.Object) continue;
                var price = Amount(d, "price");
                if (price == null) continue;
                deals.Add(new Deal(
                    id, title,
                    ShopName(d),
                    price.Value,
                    Amount(d, "regular") ?? price.Value,
                    IntProp(d, "cut") ?? 0,
                    Currency(d),
                    StrProp(d, "url")));
            }
        }
        var hasMore = root.TryGetProperty("hasMore", out var hm) && hm.ValueKind == JsonValueKind.True;
        var next = root.TryGetProperty("nextOffset", out var no) && no.ValueKind == JsonValueKind.Number
            ? no.GetInt32() : 0;
        return (deals, hasMore, next);
    }

    static string? StrProp(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    static int? IntProp(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : null;

    static decimal? Amount(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.Object &&
        p.TryGetProperty("amount", out var a) && a.ValueKind == JsonValueKind.Number
            ? a.GetDecimal() : null;

    static string ShopName(JsonElement deal) =>
        deal.TryGetProperty("shop", out var s) && s.ValueKind == JsonValueKind.Object
            ? StrProp(s, "name") ?? "?" : "?";

    static string Currency(JsonElement deal) =>
        deal.TryGetProperty("price", out var p) && p.ValueKind == JsonValueKind.Object
            ? StrProp(p, "currency") ?? "" : "";
}
