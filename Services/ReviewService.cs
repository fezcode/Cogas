using System.Globalization;
using System.Text.Json;
using Cogas.Models;

namespace Cogas.Services;

public sealed record GameReviewData(
    int? CriticScore,
    string? CriticSource,
    string? CriticUrl,
    int? PositivePercent,
    string? ReviewDesc,
    string? Url);

/// <summary>
/// Critic and player scores for a library entry, cached in SQLite.
///
/// Critic scores come from Steam's appdetails endpoint, which carries the
/// Metacritic aggregate and needs no API key. Steam only has a critic score for
/// roughly half of a typical library, so when a RAWG key is configured that
/// service fills the gaps — it also covers games that never shipped on Steam.
/// </summary>
public sealed class ReviewService
{
    readonly Db _db;
    readonly SettingsService _settings;
    readonly WikidataScores _wikidata;
    // Steam's store endpoints throttle aggressively; three at a time keeps a
    // first-run scan of a large library well inside their limit.
    readonly SemaphoreSlim _gate = new(3);

    public ReviewService(Db db, SettingsService settings, WikidataScores wikidata)
    {
        _db = db;
        _settings = settings;
        _wikidata = wikidata;
    }

    /// <summary>How a page is fetched; a test answers here instead of the network.</summary>
    public Func<string, CancellationToken, Task<string?>> Fetch { get; set; } = GetStringAsync;

    /// <summary>
    /// Whether this game has never been looked up. The store-meta row is the "we have
    /// looked" marker, written even when nothing was found, so a game is fetched once and
    /// then only when someone asks for a sync.
    /// </summary>
    public bool NeedsFetch(LibraryItem item) => _db.StoreMetaGet(TitleNormalizer.Normalize(item.Title)) == null;

    /// <param name="force">A sync: fetch again even though the game was looked up before.</param>
    public async Task<GameReviewData?> GetReviewAsync(LibraryItem item, bool force = false, CancellationToken ct = default)
    {
        var normTitle = TitleNormalizer.Normalize(item.Title);
        if (!force && _db.StoreMetaGet(normTitle) != null) return Read(normTitle);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!force && _db.StoreMetaGet(normTitle) != null) return Read(normTitle);

            var steamAppId = item.Entries.FirstOrDefault(e => e.Source == GameSource.Steam)?.SourceId;
            steamAppId ??= await FindSteamAppIdAsync(item.Title, ct).ConfigureAwait(false);

            int? critic = null;
            string? criticSource = null, criticUrl = null, reviewDesc = null, storeUrl = null;
            int? positivePercent = null;
            StoreMetaRow? storeMeta = null;

            if (!string.IsNullOrEmpty(steamAppId))
            {
                storeUrl = $"https://store.steampowered.com/app/{steamAppId}/";
                // One appdetails request carries the score, the price and the genres.
                // Parse it once and keep all of it rather than paying the throttle twice.
                var details = await SteamAppDetailsAsync(steamAppId, ct).ConfigureAwait(false);
                critic = details.CriticScore;
                criticUrl = details.CriticUrl;
                if (critic != null) criticSource = "Metacritic";
                storeMeta = new StoreMetaRow(
                    details.Price, details.Currency, details.DiscountPercent,
                    details.IsFree, details.Genres, details.ReleaseDate);
                (positivePercent, reviewDesc) = await SteamUserReviewsAsync(steamAppId, ct).ConfigureAwait(false);
            }

            // Steam has no Metacritic block for roughly half a library, and nothing at
            // all for games it does not sell. Wikidata records the same aggregates and
            // needs no key, so it is tried before falling back to a keyed service.
            if (critic == null)
            {
                var wd = await _wikidata.LookupAsync(item.Title, ct).ConfigureAwait(false);
                if (wd != null)
                {
                    critic = wd.Value;
                    criticSource = wd.Source;
                    criticUrl = wd.Url;
                }
            }

            if (critic == null && !string.IsNullOrWhiteSpace(_settings.RawgKey))
            {
                var rawg = await RawgCriticScoreAsync(item.Title, _settings.RawgKey!, ct).ConfigureAwait(false);
                if (rawg != null)
                {
                    critic = rawg.Value.Score;
                    criticUrl = rawg.Value.Url;
                    criticSource = "RAWG";
                }
            }

            // Written even when empty, and even when the review lookup found nothing:
            // the row is what stops this game being re-fetched on every scan. A sync that
            // reached nothing keeps what an earlier lookup stored.
            var old = _db.StoreMetaGet(normTitle);
            if (storeMeta != null || old == null)
                _db.StoreMetaSet(normTitle, storeMeta ?? new StoreMetaRow(
                    null, null, 0, false, Array.Empty<string>(), null));

            if (critic == null && positivePercent == null && reviewDesc == null) return Read(normTitle);

            var row = new ReviewRow(critic, criticSource, criticUrl, positivePercent, reviewDesc, storeUrl, null);
            _db.ReviewSet(row, normTitle);
            return ToData(row);
        }
        catch (OperationCanceledException)
        {
            return Read(normTitle);
        }
        catch
        {
            // Offline or throttled: whatever an earlier lookup found still stands, and the
            // marker is set so the next start does not try again by itself.
            if (_db.StoreMetaGet(normTitle) == null)
                _db.StoreMetaSet(normTitle, new StoreMetaRow(null, null, 0, false, Array.Empty<string>(), null));
            return Read(normTitle);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Storefront metadata for a game, if the review lookup has already cached it.
    /// Never fetches: it only reports what the shared appdetails call already stored.
    /// </summary>
    public StoreMetaRow? StoreMetaFor(LibraryItem item) =>
        _db.StoreMetaGet(TitleNormalizer.Normalize(item.Title));

    /// <summary>What an earlier lookup stored. A gap is filled by a sync, never by a timer.</summary>
    GameReviewData? Read(string normTitle) => _db.ReviewGet(normTitle) is { } row ? ToData(row) : null;

    static GameReviewData ToData(ReviewRow r) =>
        new(r.CriticScore, r.CriticSource, r.CriticUrl, r.PositivePercent, r.ScoreDesc, r.Url);

    // ---- Steam ----

    async Task<string?> FindSteamAppIdAsync(string title, CancellationToken ct)
    {
        var url = $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(title)}&l=english&cc=US";
        var json = await Fetch(url, ct).ConfigureAwait(false);
        if (json == null) return null;

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var candidate in items.EnumerateArray())
        {
            var name = candidate.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String
                ? n.GetString() : null;
            if (name == null || !IsSameGame(title, name)) continue;
            if (candidate.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number)
                return id.GetInt64().ToString();
        }
        return null;
    }

    async Task<SteamAppDetails> SteamAppDetailsAsync(string appId, CancellationToken ct)
    {
        var json = await Fetch(
            $"https://store.steampowered.com/api/appdetails?appids={appId}&l=english", ct).ConfigureAwait(false);
        return json == null ? SteamAppDetails.Empty : SteamAppDetails.Parse(json, appId);
    }

    async Task<(int? Percent, string? Desc)> SteamUserReviewsAsync(string appId, CancellationToken ct)
    {
        var json = await Fetch(
            $"https://store.steampowered.com/appreviews/{appId}?json=1&language=all&purchase_type=all", ct)
            .ConfigureAwait(false);
        if (json == null) return (null, null);

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("query_summary", out var q) || q.ValueKind != JsonValueKind.Object)
            return (null, null);

        var desc = q.TryGetProperty("review_score_desc", out var d) && d.ValueKind == JsonValueKind.String
            ? d.GetString() : null;
        var total = q.TryGetProperty("total_reviews", out var t) && t.ValueKind == JsonValueKind.Number ? t.GetInt32() : 0;
        var positive = q.TryGetProperty("total_positive", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
        if (total <= 0) return (null, desc);
        return ((int)Math.Round(positive / (double)total * 100), desc);
    }

    // ---- RAWG ----

    async Task<(int Score, string? Url)?> RawgCriticScoreAsync(string title, string key, CancellationToken ct)
    {
        var url = $"https://api.rawg.io/api/games?key={Uri.EscapeDataString(key)}" +
                  $"&search={Uri.EscapeDataString(title)}&page_size=5";
        var json = await Fetch(url, ct).ConfigureAwait(false);
        if (json == null) return null;

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var g in results.EnumerateArray())
        {
            var name = g.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            if (name == null || !IsSameGame(title, name)) continue;
            if (!g.TryGetProperty("metacritic", out var mc) || mc.ValueKind != JsonValueKind.Number) continue;
            var score = mc.GetInt32();
            if (score <= 0) continue;
            var slug = g.TryGetProperty("slug", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
            return (score, slug != null ? $"https://rawg.io/games/{slug}" : null);
        }
        return null;
    }

    /// <summary>Verifies a RAWG/Steam key works, returning a human-readable result.</summary>
    public async Task<string> TestRawgKeyAsync(string key, CancellationToken ct = default)
    {
        try
        {
            var hit = await RawgCriticScoreAsync("Portal 2", key, ct).ConfigureAwait(false);
            return hit != null
                ? $"RAWG key works — Portal 2 scored {hit.Value.Score}."
                : "RAWG answered but returned no score. Check the key in Settings.";
        }
        catch (Exception ex)
        {
            return "RAWG key test failed: " + ex.Message;
        }
    }

    // ---- helpers ----

    static async Task<string?> GetStringAsync(string url, CancellationToken ct)
    {
        using var resp = await Http.Client.GetAsync(url, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Words a storefront may append to a title while still meaning the same game.
    /// Anything else in the tail — most importantly a sequel number — is a different
    /// game, which is what stops "Hades" from matching "Hades II".
    /// </summary>
    static readonly HashSet<string> EditionWords = new(StringComparer.Ordinal)
    {
        "edition", "definitive", "remastered", "remaster", "anniversary", "goty", "complete",
        "deluxe", "ultimate", "enhanced", "redux", "hd", "remake", "directors", "director",
        "cut", "the", "game", "of", "year", "pc", "standard", "classic", "gold", "premium",
        "collection", "bundle", "reloaded", "extended", "special",
    };

    public static bool IsSameGame(string query, string candidate)
    {
        var q = TitleNormalizer.Normalize(query);
        var c = TitleNormalizer.Normalize(candidate);
        if (q.Length == 0 || c.Length == 0) return false;
        if (q == c) return true;
        // "WATCH_DOGS2" (Ubisoft) and "Watch_Dogs® 2" (Steam) differ only in where
        // the spaces fall, as do "FarCry 4" and "Far Cry 4".
        if (q.Replace(" ", "") == c.Replace(" ", "")) return true;

        // Only ever accept a candidate that extends the query, never one that
        // merely contains it somewhere in the middle.
        if (!c.StartsWith(q + " ", StringComparison.Ordinal)) return false;

        var tail = c[(q.Length + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return tail.Length > 0 && tail.All(w => EditionWords.Contains(w) || IsYear(w));
    }

    static bool IsYear(string w) => w.Length == 4 && w.All(char.IsAsciiDigit);
}
