using System.Text.Json;

namespace Cogas.Services;

/// <summary>
/// A Store game's wide art: full-screen key art when the publisher made some,
/// else a smaller hero or a screenshot. Either may be null.
/// </summary>
public sealed record MsStoreArt(string? KeyArt, string? Fallback)
{
    public static readonly MsStoreArt None = new(null, null);
}

/// <summary>
/// Microsoft's public storefront catalog, looked up by package family name.
///
/// This is the only reliable way to tell a Store *game* from a Store *app*: the
/// package manifest carries no category that distinguishes them, so guessing from
/// names drops real games and admits utilities. The catalog answers directly with
/// ProductType, and throws in the poster art and product id while it is at it.
///
/// Answers are cached permanently per package — a package's identity never changes,
/// and a new version installs under a new full name but the same family name.
/// </summary>
public sealed class MsStoreCatalog
{
    const string Endpoint = "https://displaycatalog.mp.microsoft.com/v7.0/products/lookup";

    readonly Db _db;
    readonly SettingsService _settings;
    readonly SemaphoreSlim _gate = new(4);

    public MsStoreCatalog(Db db, SettingsService settings)
    {
        _db = db;
        _settings = settings;
    }

    /// <summary>Cached answer only — never hits the network. Used to stay usable offline.</summary>
    public MsStoreCatalogRow? Cached(string pfn) => _db.MsCatalogGet(pfn);

    public async Task<MsStoreCatalogRow?> LookupAsync(string pfn, CancellationToken ct = default)
    {
        if (_db.MsCatalogGet(pfn) is { } cached) return cached;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_db.MsCatalogGet(pfn) is { } afterWait) return afterWait;

            var url = $"{Endpoint}?alternateId=PackageFamilyName&value={Uri.EscapeDataString(pfn)}" +
                      $"&market={_settings.Country}&languages=en-US&fieldsTemplate=Details";
            using var resp = await Http.Client.GetAsync(url, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null; // unknown to the Store; retry next scan

            var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            var row = Parse(pfn, json);
            if (row != null) _db.MsCatalogSet(row);
            return row;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch
        {
            return null; // offline or throttled — the provider falls back to its cache
        }
        finally
        {
            _gate.Release();
        }
    }

    public static MsStoreCatalogRow? Parse(string pfn, string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("Products", out var products) ||
            products.ValueKind != JsonValueKind.Array || products.GetArrayLength() == 0)
            return null;

        var p = products[0];
        var productId = Str(p, "ProductId");
        var type = Str(p, "ProductType");
        var isGame = string.Equals(type, "Game", StringComparison.OrdinalIgnoreCase);

        string? title = null;
        string? cover = null;
        if (p.TryGetProperty("LocalizedProperties", out var locs) &&
            locs.ValueKind == JsonValueKind.Array && locs.GetArrayLength() > 0)
        {
            var loc = locs[0];
            title = Str(loc, "ProductTitle");
            cover = BestCover(loc);
        }

        return new MsStoreCatalogRow(pfn, productId, title, isGame, cover);
    }

    /// <summary>
    /// Prefers tall art for the 2:3 cover grid, then square, then anything usable.
    /// </summary>
    static string? BestCover(JsonElement loc)
    {
        if (!loc.TryGetProperty("Images", out var images) || images.ValueKind != JsonValueKind.Array)
            return null;

        var candidates = new List<(string Purpose, int W, int H, string Uri)>();
        foreach (var img in images.EnumerateArray())
        {
            var uri = Str(img, "Uri");
            var purpose = Str(img, "ImagePurpose");
            if (uri == null || purpose == null) continue;
            var w = Int(img, "Width");
            var h = Int(img, "Height");
            candidates.Add((purpose, w, h, uri.StartsWith("//", StringComparison.Ordinal) ? "https:" + uri : uri));
        }
        if (candidates.Count == 0) return null;

        // Poster/BoxArt are the portrait shapes; among Hero/Logo/Tile take the
        // tallest large one so the tile has something decent to crop.
        foreach (var wanted in new[] { "Poster", "BoxArt" })
        {
            var hit = candidates.Where(c => c.Purpose == wanted).OrderByDescending(c => c.H).FirstOrDefault();
            if (hit.Uri != null) return hit.Uri;
        }

        var tall = candidates
            .Where(c => c.H >= c.W && c.H >= 300 && c.Purpose != "Screenshot")
            .OrderByDescending(c => c.H)
            .FirstOrDefault();
        if (tall.Uri != null) return tall.Uri;

        return candidates
            .Where(c => c.Purpose is "Logo" or "Tile" or "Hero")
            .OrderByDescending(c => c.W * c.H)
            .Select(c => c.Uri)
            .FirstOrDefault();
    }

    // ---- Big Picture art ----

    readonly System.Collections.Concurrent.ConcurrentDictionary<string, Task<MsStoreArt>> _art = new();

    /// <summary>
    /// The wide artwork the catalog has for a package, for Big Picture. Fetched when
    /// a game is first shown rather than during the scan — only a handful of games
    /// are ever looked at — and kept for the session. Never throws.
    /// </summary>
    public Task<MsStoreArt> ArtAsync(string pfn) => _art.GetOrAdd(pfn, FetchArtAsync);

    async Task<MsStoreArt> FetchArtAsync(string pfn)
    {
        try
        {
            var url = $"{Endpoint}?alternateId=PackageFamilyName&value={Uri.EscapeDataString(pfn)}" +
                      $"&market={_settings.Country}&languages=en-US&fieldsTemplate=Details";
            using var resp = await Http.Client.GetAsync(url).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return MsStoreArt.None;
            return ParseArt(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
        }
        catch
        {
            _art.TryRemove(pfn, out _); // offline: try again next time it is shown
            return MsStoreArt.None;
        }
    }

    /// <summary>
    /// Xbox titles publish full-screen key art ("SuperHeroArt", 16:9, usually
    /// without text) — the right thing to fill a screen with. Older Store apps
    /// only have a smaller landscape hero and screenshots, which are kept as a
    /// fallback for when nothing better turns up.
    /// </summary>
    public static MsStoreArt ParseArt(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Products", out var products) ||
                products.ValueKind != JsonValueKind.Array || products.GetArrayLength() == 0)
                return MsStoreArt.None;
            var product = products[0];
            if (!product.TryGetProperty("LocalizedProperties", out var locs) ||
                locs.ValueKind != JsonValueKind.Array || locs.GetArrayLength() == 0 ||
                !locs[0].TryGetProperty("Images", out var images) || images.ValueKind != JsonValueKind.Array)
                return MsStoreArt.None;

            var all = new List<(string Purpose, int W, int H, string Uri)>();
            foreach (var img in images.EnumerateArray())
            {
                var uri = Str(img, "Uri");
                var purpose = Str(img, "ImagePurpose");
                if (uri == null || purpose == null) continue;
                all.Add((purpose, Int(img, "Width"), Int(img, "Height"),
                    uri.StartsWith("//", StringComparison.Ordinal) ? "https:" + uri : uri));
            }

            string? Largest(Func<(string Purpose, int W, int H, string Uri), bool> keep) => all
                .Where(keep).OrderByDescending(c => (long)c.W * c.H).Select(c => c.Uri).FirstOrDefault();

            var super = Largest(c => c.Purpose == "SuperHeroArt" && c.W >= 1280);
            var other = Largest(c => c.Purpose is "Hero" or "TitledHeroArt" && c.W > c.H && c.W >= 800)
                        ?? Largest(c => c.Purpose == "Screenshot" && c.W > c.H && c.W >= 1000);
            return new MsStoreArt(super, other);
        }
        catch (JsonException)
        {
            return MsStoreArt.None;
        }
    }

    static string? Str(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;

    static int Int(JsonElement el, string name) =>
        el.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
}
