using System.Text.Json;
using System.Text.RegularExpressions;

namespace Cogas.Services;

public enum LookupOutcome
{
    Found,
    NotFound,
    /// <summary>Wikidata could not be asked. Not the same as "it has no such game".</summary>
    Failed,
}

public readonly record struct WikidataMatch(LookupOutcome Outcome, string? Id = null)
{
    public static WikidataMatch NotFound => new(LookupOutcome.NotFound);
    public static WikidataMatch Failed => new(LookupOutcome.Failed);
}

/// <summary>Finding a game's Wikidata item; a seam so identity can be tested without the network.</summary>
public interface IWikidataGames
{
    /// <param name="property">The store-id property, e.g. <see cref="WikidataClient.SteamAppId"/>.</param>
    Task<WikidataMatch> ByStoreIdAsync(string property, string storeId, CancellationToken ct = default);

    Task<WikidataMatch> ByTitleAsync(string title, CancellationToken ct = default);
}

/// <summary>
/// The one door to Wikidata. Wikimedia throttles anonymous callers, so every request
/// from anywhere in Cogas waits its turn here, with a pause between them.
/// </summary>
public sealed partial class WikidataClient : IWikidataGames
{
    public const string Api = "https://www.wikidata.org/w/api.php";

    // Checked against wikidata.org on 2026-12-06.
    public const string SteamAppId = "P1733";
    public const string GogAppId = "P2725";

    /// <summary>
    /// "Instance of" values that mean a game: video game, remake, remaster, expansion,
    /// DLC, compilation, project, browser game, cancelled game, open-source game, episode.
    /// </summary>
    static readonly HashSet<string> GameClasses = new(StringComparer.Ordinal)
    {
        "Q7889", "Q4393107", "Q65963104", "Q209163", "Q1066707", "Q16070115",
        "Q64170203", "Q848991", "Q61475894", "Q21125433", "Q90181054",
    };

    readonly SemaphoreSlim _gate = new(1);
    DateTime _nextAllowedUtc = DateTime.MinValue;

    /// <summary>The response body, or null when the request failed for any reason.</summary>
    public async Task<string?> GetAsync(string query, CancellationToken ct = default)
    {
        try
        {
            await _gate.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        try
        {
            var wait = _nextAllowedUtc - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct).ConfigureAwait(false);
            _nextAllowedUtc = DateTime.UtcNow.AddMilliseconds(350);

            using var resp = await Http.Client.GetAsync(Api + "?" + query, ct).ConfigureAwait(false);
            return resp.IsSuccessStatusCode
                ? await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false)
                : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<WikidataMatch> ByStoreIdAsync(string property, string storeId, CancellationToken ct = default)
    {
        // The id goes into a search expression; anything but a plain token is not a store id.
        if (!PlainToken().IsMatch(storeId)) return WikidataMatch.NotFound;
        var json = await GetAsync(
            $"action=query&list=search&srsearch={Uri.EscapeDataString($"haswbstatement:{property}={storeId}")}" +
            "&srnamespace=0&srlimit=5&format=json", ct).ConfigureAwait(false);
        if (json == null) return WikidataMatch.Failed;

        var ids = ParseSearchIds(json);
        if (ids == null) return WikidataMatch.Failed;
        return ids.Count > 0 ? new WikidataMatch(LookupOutcome.Found, ids[0]) : WikidataMatch.NotFound;
    }

    public async Task<WikidataMatch> ByTitleAsync(string title, CancellationToken ct = default)
    {
        var json = await GetAsync(
            $"action=wbsearchentities&search={Uri.EscapeDataString(title)}&language=en&type=item&limit=8&format=json",
            ct).ConfigureAwait(false);
        if (json == null) return WikidataMatch.Failed;

        // The same guard the score lookup uses, so "Hades" never takes "Hades II".
        var candidates = ParseTitleHits(json).Where(h => ReviewService.IsSameGame(title, h.Label))
            .Select(h => h.Id).Distinct().ToList();
        if (candidates.Count == 0) return WikidataMatch.NotFound;

        var entities = await GetAsync(
            $"action=wbgetentities&ids={string.Join("|", candidates)}&props=claims&format=json", ct).ConfigureAwait(false);
        if (entities == null) return WikidataMatch.Failed;

        var kinds = ParseInstanceOf(entities);
        var game = candidates.FirstOrDefault(id => kinds.TryGetValue(id, out var k) && IsVideoGame(k));
        return game != null ? new WikidataMatch(LookupOutcome.Found, game) : WikidataMatch.NotFound;
    }

    /// <summary>Item ids from a <c>list=search</c> response, or null when it is not one.</summary>
    public static List<string>? ParseSearchIds(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("query", out var query) ||
                !query.TryGetProperty("search", out var hits) || hits.ValueKind != JsonValueKind.Array)
                return null;
            return hits.EnumerateArray()
                .Select(h => h.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null)
                .Where(t => t != null && ItemId().IsMatch(t))
                .Select(t => t!)
                .ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Id and English label of each hit in a <c>wbsearchentities</c> response.</summary>
    public static List<(string Id, string Label)> ParseTitleHits(string json)
    {
        var list = new List<(string, string)>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("search", out var hits) || hits.ValueKind != JsonValueKind.Array)
                return list;
            foreach (var hit in hits.EnumerateArray())
            {
                var id = hit.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String ? i.GetString() : null;
                var label = hit.TryGetProperty("label", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null;
                if (id != null && label != null && ItemId().IsMatch(id)) list.Add((id, label));
            }
        }
        catch (JsonException)
        {
        }
        return list;
    }

    /// <summary>Each entity's "instance of" (P31) values from a <c>wbgetentities</c> response.</summary>
    public static Dictionary<string, List<string>> ParseInstanceOf(string json)
    {
        var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("entities", out var entities) || entities.ValueKind != JsonValueKind.Object)
                return map;
            foreach (var entity in entities.EnumerateObject())
            {
                var kinds = new List<string>();
                if (entity.Value.ValueKind == JsonValueKind.Object &&
                    entity.Value.TryGetProperty("claims", out var claims) && claims.ValueKind == JsonValueKind.Object &&
                    claims.TryGetProperty("P31", out var p31) && p31.ValueKind == JsonValueKind.Array)
                {
                    foreach (var st in p31.EnumerateArray())
                        if (st.TryGetProperty("mainsnak", out var snak) &&
                            snak.TryGetProperty("datavalue", out var dv) &&
                            dv.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.Object &&
                            v.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String)
                            kinds.Add(id.GetString()!);
                }
                map[entity.Name] = kinds;
            }
        }
        catch (JsonException)
        {
        }
        return map;
    }

    public static bool IsVideoGame(IEnumerable<string> instanceOf) => instanceOf.Any(GameClasses.Contains);

    [GeneratedRegex("^Q[1-9][0-9]*$")]
    private static partial Regex ItemId();

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}$")]
    private static partial Regex PlainToken();
}
