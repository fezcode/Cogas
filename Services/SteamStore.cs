using System.Runtime.CompilerServices;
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

    // ---- tags ----
    //
    // Three keyless endpoints cooperate here: the popular-tag list gives ids and
    // names, GetItems gives one app's weight-ordered tagids, and the infinite-search
    // endpoint browses the catalogue by tag. All are per-session caches: tags move
    // slowly, and nothing here is worth a database table.

    List<SteamTag>? _tags;
    DateTime _tagsAtUtc;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<string>> _appTags = new();
    static readonly TimeSpan TagsCacheFor = TimeSpan.FromHours(24);

    /// <summary>Steam's popular-tag list (~450 entries), cached for the session.</summary>
    public async Task<IReadOnlyList<SteamTag>> TagsAsync(CancellationToken ct = default)
    {
        if (_tags is { } cached && DateTime.UtcNow - _tagsAtUtc < TagsCacheFor) return cached;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_tags is { } afterWait && DateTime.UtcNow - _tagsAtUtc < TagsCacheFor) return afterWait;

            var json = await Http.Client
                .GetStringAsync("https://store.steampowered.com/tagdata/populartags/english", ct)
                .ConfigureAwait(false);
            var tags = SteamTag.ParsePopular(json);
            if (tags.Count > 0)
            {
                _tags = tags;
                _tagsAtUtc = DateTime.UtcNow;
            }
            return tags;
        }
        catch
        {
            return _tags ?? new List<SteamTag>();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// One app's tags as names, strongest first, capped at ten. Ids the popular list
    /// does not know are skipped — an obscure tag nobody can browse is not worth a
    /// chip. Empty when Steam cannot be reached.
    /// </summary>
    public async Task<IReadOnlyList<string>> AppTagNamesAsync(string appId, CancellationToken ct = default)
    {
        if (_appTags.TryGetValue(appId, out var cached)) return cached;

        var byId = (await TagsAsync(ct).ConfigureAwait(false)).ToDictionary(t => t.Id, t => t.Name);
        if (byId.Count == 0) return Array.Empty<string>();

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var input = $"{{\"ids\":[{{\"appid\":{appId}}}]," +
                        $"\"context\":{{\"language\":\"english\",\"country_code\":\"{Country}\"}}," +
                        "\"data_request\":{\"include_tag_count\":20}}";
            var url = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" +
                      Uri.EscapeDataString(input);
            var ids = SteamTag.ParseAppTagIds(await Http.Client.GetStringAsync(url, ct).ConfigureAwait(false));

            var names = ids
                .Where(byId.ContainsKey)
                .Select(id => byId[id])
                .Take(10)
                .ToList();
            _appTags[appId] = names;
            return names;
        }
        catch
        {
            return Array.Empty<string>();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Browses the storefront: a title term, tag filters, or both at once — the
    /// infinite-scroll endpoint accepts any combination. Returns the top rows and the
    /// catalogue's total for that query.
    /// </summary>
    public async Task<(List<SteamTagRow> Rows, int TotalCount)> BrowseAsync(
        string term, IReadOnlyList<int> tagIds, int count = 50, CancellationToken ct = default)
    {
        var url = "https://store.steampowered.com/search/results/" +
                  $"?term={Uri.EscapeDataString(term)}&tags={string.Join(',', tagIds)}&count={count}&start=0" +
                  $"&cc={Uri.EscapeDataString(Country)}&l=english&infinite=1&json=1";

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            return SteamTagSearch.Parse(await Http.Client.GetStringAsync(url, ct).ConfigureAwait(false));
        }
        finally
        {
            _gate.Release();
        }
    }

    // ---- many apps at once ----

    /// <summary>How many apps one GetItems call asks for. Steam answers more, but
    /// fifty keeps the URL short and lets a long list fill in visibly.</summary>
    public const int ItemsBatchSize = 50;

    /// <summary>
    /// Name, price, release and header image for many apps in a few requests, from
    /// the keyless IStoreBrowseService rather than one throttled appdetails call per
    /// app — so a 300-game wishlist is six calls, not a rate-limit gamble. Each batch
    /// comes back in the order asked for, so a caller can show it as it lands. Apps
    /// Steam does not answer for are simply absent. Not cached: the one caller loads
    /// once per session.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<SteamStoreItem>> ItemsAsync(
        IReadOnlyList<string> appIds, [EnumeratorCancellation] CancellationToken ct = default)
    {
        // Ids are spliced into JSON, so only numeric ones may pass.
        var wanted = appIds.Where(id => id.Length > 0 && id.All(char.IsDigit)).ToList();

        for (var start = 0; start < wanted.Count; start += ItemsBatchSize)
        {
            var slice = wanted.Skip(start).Take(ItemsBatchSize).ToList();
            var ids = string.Join(',', slice.Select(id => $"{{\"appid\":{id}}}"));
            var input = $"{{\"ids\":[{ids}]," +
                        $"\"context\":{{\"language\":\"english\",\"country_code\":\"{Country}\"}}," +
                        "\"data_request\":{\"include_basic_info\":true,\"include_release\":true,\"include_assets\":true}}";
            var url = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" +
                      Uri.EscapeDataString(input);

            List<SteamStoreItem> items;
            await _gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                items = SteamStoreItem.Parse(await Http.Client.GetStringAsync(url, ct).ConfigureAwait(false));
            }
            finally
            {
                _gate.Release();
            }

            // Back in the order asked for, whatever order Steam answered in.
            var byId = items.ToDictionary(i => i.AppId, StringComparer.Ordinal);
            yield return slice.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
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
