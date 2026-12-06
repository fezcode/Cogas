using System.Text.Json;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Critic aggregates from Wikidata, which records them as "review score" (P444)
/// statements qualified by the publication that issued them (P447).
///
/// This is the only keyless source that covers games Steam does not sell — Xbox and
/// Epic exclusives, console-first releases — so it fills the gap between Steam's
/// Metacritic block and the optional RAWG key.
///
/// Wikimedia throttles anonymous callers, so requests go through the shared
/// <see cref="WikidataClient"/> and every result is cached by <see cref="ReviewService"/>.
/// </summary>
public sealed class WikidataScores
{
    // Verified against each entity's English Wikipedia sitelink.
    const string MetacriticQ = "Q150248";
    const string OpenCriticQ = "Q21039459";

    readonly WikidataClient _client;

    /// <param name="client">Shared with everything else that asks Wikidata, so one throttle covers them all.</param>
    public WikidataScores(WikidataClient client) => _client = client;

    public sealed record Score(int Value, string Source, string? Url);

    public async Task<Score?> LookupAsync(string title, CancellationToken ct = default)
    {
        try
        {
            var entityId = await FindGameEntityAsync(title, ct).ConfigureAwait(false);
            if (entityId == null) return null;

            var json = await _client.GetAsync(
                $"action=wbgetclaims&entity={entityId}&property=P444&format=json", ct).ConfigureAwait(false);
            return json == null ? null : ParseScore(json, entityId);
        }
        catch
        {
            return null;
        }
    }

    async Task<string?> FindGameEntityAsync(string title, CancellationToken ct)
    {
        var json = await _client.GetAsync(
            $"action=wbsearchentities&search={Uri.EscapeDataString(title)}" +
            "&language=en&type=item&limit=5&format=json", ct).ConfigureAwait(false);
        if (json == null) return null;

        // The same guard the Steam lookup uses, so "Hades" never takes "Hades II".
        foreach (var (id, label) in WikidataClient.ParseTitleHits(json))
            if (ReviewService.IsSameGame(title, label)) return id;
        return null;
    }

    public static Score? ParseScore(string claimsJson, string? entityId = null)
    {
        using var doc = JsonDocument.Parse(claimsJson);
        if (!doc.RootElement.TryGetProperty("claims", out var claims) ||
            !claims.TryGetProperty("P444", out var statements) ||
            statements.ValueKind != JsonValueKind.Array)
            return null;

        Score? metacritic = null, opencritic = null;

        foreach (var st in statements.EnumerateArray())
        {
            var raw = st.TryGetProperty("mainsnak", out var snak) &&
                      snak.TryGetProperty("datavalue", out var dv) &&
                      dv.TryGetProperty("value", out var val) && val.ValueKind == JsonValueKind.String
                ? val.GetString() : null;
            if (raw == null) continue;

            var publisher = PublisherOf(st);
            if (publisher == null) continue;

            var score = ParseOutOfHundred(raw);
            if (score == null) continue;

            var url = entityId != null ? $"https://www.wikidata.org/wiki/{entityId}" : null;
            if (publisher == MetacriticQ) metacritic ??= new Score(score.Value, "Metacritic", url);
            else if (publisher == OpenCriticQ) opencritic ??= new Score(score.Value, "OpenCritic", url);
        }

        return metacritic ?? opencritic;
    }

    static string? PublisherOf(JsonElement statement) =>
        statement.TryGetProperty("qualifiers", out var q) &&
        q.TryGetProperty("P447", out var p447) && p447.ValueKind == JsonValueKind.Array &&
        p447.GetArrayLength() > 0 &&
        p447[0].TryGetProperty("datavalue", out var dv) &&
        dv.TryGetProperty("value", out var v) &&
        v.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String
            ? id.GetString()
            : null;

    /// <summary>
    /// Wikidata records scores as free text: "93/100", "9/10", "4.5/5", "88%".
    /// Only forms that convert cleanly to a 0-100 aggregate are accepted.
    /// </summary>
    public static int? ParseOutOfHundred(string raw)
    {
        raw = raw.Trim();

        if (raw.EndsWith('%') &&
            double.TryParse(raw[..^1], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var pct))
            return Clamp(pct);

        var slash = raw.IndexOf('/');
        if (slash <= 0) return null;

        if (!double.TryParse(raw[..slash], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var value) ||
            !double.TryParse(raw[(slash + 1)..], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var max) ||
            max <= 0)
            return null;

        return Clamp(value / max * 100);
    }

    static int? Clamp(double v) => v is >= 0 and <= 100 ? (int)Math.Round(v) : null;
}
