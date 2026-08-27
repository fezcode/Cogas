using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Searching Steam's storefront and fetching a game's store page.
///
/// Both endpoints are the undocumented store ones — no API key, and they throttle
/// hard — so this follows the same discipline as <see cref="ReviewService"/>: a
/// concurrency gate, and pages cached in SQLite rather than re-fetched per visit.
///
/// Region matters here in a way it does not for scores: price and availability are
/// per-country, so the user's configured country is part of every request and part
/// of the cache key.
/// </summary>
public sealed class SteamStore
{
    readonly Db _db;
    readonly SettingsService _settings;

    // Two at a time. Browsing is interactive, so this is about not tripping the
    // storefront's limiter while someone clicks down a result list.
    readonly SemaphoreSlim _gate = new(2);

    static readonly TimeSpan CacheFor = TimeSpan.FromDays(1);

    public SteamStore(Db db, SettingsService settings)
    {
        _db = db;
        _settings = settings;
    }

    string Country => _settings.Country;

    /// <summary>
    /// Search the storefront. Never cached: results are query-shaped and cheap, and a
    /// stale search is more confusing than a slow one.
    /// </summary>
    public async Task<List<SteamSearchResult>> SearchAsync(string term, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(term)) return new List<SteamSearchResult>();

        var url = "https://store.steampowered.com/api/storesearch/" +
                  $"?term={Uri.EscapeDataString(term)}&l=english&cc={Uri.EscapeDataString(Country)}";

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return SteamSearchResult.Parse(await Http.Client.GetStringAsync(url, ct).ConfigureAwait(false));
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// The store page for one app, from cache when it is fresh. Returns null only when
    /// Steam could not be reached and nothing was cached.
    /// </summary>
    public async Task<SteamAppDetails?> PageAsync(string appId, CancellationToken ct = default)
    {
        if (ReadCache(appId) is { } cached) return cached;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (ReadCache(appId) is { } afterWait) return afterWait;

            var url = $"https://store.steampowered.com/api/appdetails?appids={Uri.EscapeDataString(appId)}" +
                      $"&l=english&cc={Uri.EscapeDataString(Country)}";
            var json = await Http.Client.GetStringAsync(url, ct).ConfigureAwait(false);

            var page = SteamAppDetails.Parse(json, appId);
            // A success:false answer means throttled or unknown, and caching that would
            // pin an empty page for a day.
            if (page != SteamAppDetails.Empty) _db.StorePageSet(appId, Country, json);
            return page;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch
        {
            // Fall back to a stale page over showing nothing.
            return ReadCache(appId, ignoreAge: true);
        }
        finally
        {
            _gate.Release();
        }
    }

    // ---- featured / specials ----
    //
    // Cached in memory rather than SQLite: the front page rotates on Steam's side,
    // so a stale copy is only worth keeping for the session, not across restarts.
    SteamFeatured? _featured;
    DateTime _featuredAtUtc;
    static readonly TimeSpan FeaturedCacheFor = TimeSpan.FromHours(1);

    /// <summary>
    /// What Steam's front page is showing right now — top sellers, specials, new
    /// releases. Returns <see cref="SteamFeatured.Empty"/> when Steam cannot be
    /// reached and nothing is cached.
    /// </summary>
    public async Task<SteamFeatured> FeaturedAsync(CancellationToken ct = default)
    {
        if (_featured is { } fresh && DateTime.UtcNow - _featuredAtUtc < FeaturedCacheFor)
            return fresh;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_featured is { } afterWait && DateTime.UtcNow - _featuredAtUtc < FeaturedCacheFor)
                return afterWait;

            var url = "https://store.steampowered.com/api/featuredcategories" +
                      $"?l=english&cc={Uri.EscapeDataString(Country)}";
            var page = SteamFeatured.Parse(await Http.Client.GetStringAsync(url, ct).ConfigureAwait(false));
            if (page.Any)
            {
                _featured = page;
                _featuredAtUtc = DateTime.UtcNow;
            }
            return page;
        }
        catch
        {
            // A stale front page beats an empty one.
            return _featured ?? SteamFeatured.Empty;
        }
        finally
        {
            _gate.Release();
        }
    }

    SteamAppDetails? ReadCache(string appId, bool ignoreAge = false)
    {
        var row = _db.StorePageGet(appId, Country);
        if (row == null) return null;
        if (!ignoreAge &&
            (row.Value.UpdatedUtc is not { } stamped || DateTime.UtcNow - stamped > CacheFor))
            return null;

        try
        {
            return SteamAppDetails.Parse(row.Value.Payload, appId);
        }
        catch
        {
            return null;
        }
    }
}
