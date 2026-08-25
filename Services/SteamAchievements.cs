using System.Text.Json;

namespace Cogas.Services;

/// <summary>One achievement for one player, with how rare it is if that is known.</summary>
public sealed record SteamAchievement(
    string ApiName,
    string DisplayName,
    string? Description,
    bool Unlocked,
    DateTime? UnlockedUtc,
    double? GlobalPercent);

/// <summary>A game's achievement standing: how many of how many, and the detail.</summary>
public sealed record AchievementSummary(
    int Unlocked,
    int Total,
    IReadOnlyList<SteamAchievement> Achievements)
{
    public static readonly AchievementSummary None = new(0, 0, Array.Empty<SteamAchievement>());

    public bool Any => Total > 0;

    public int Percent => Total > 0 ? (int)Math.Round(Unlocked / (double)Total * 100) : 0;

    /// <summary>Unlocked achievements, rarest first — the ones worth bragging about.</summary>
    public IEnumerable<SteamAchievement> RarestUnlocked => Achievements
        .Where(a => a.Unlocked && a.GlobalPercent != null)
        .OrderBy(a => a.GlobalPercent);
}

/// <summary>
/// Parsers for Steam's achievement endpoints.
///
/// GetPlayerAchievements is asked with <c>l=english</c>, which makes it return the
/// display name and description inline. That removes any need for GetSchemaForGame,
/// which is the expensive per-app call, so a game costs one keyed request plus one
/// unkeyed one for rarity.
/// </summary>
public static class SteamAchievements
{
    public static AchievementSummary ParsePlayerAchievements(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("playerstats", out var stats) ||
            stats.ValueKind != JsonValueKind.Object ||
            !stats.TryGetProperty("achievements", out var list) ||
            list.ValueKind != JsonValueKind.Array)
            return AchievementSummary.None;

        var items = new List<SteamAchievement>();
        foreach (var a in list.EnumerateArray())
        {
            var api = Text(a, "apiname");
            if (api == null) continue;

            var achieved = a.TryGetProperty("achieved", out var ach) &&
                           ach.ValueKind == JsonValueKind.Number && ach.GetInt32() == 1;
            var unlockedAt = a.TryGetProperty("unlocktime", out var t) &&
                             t.ValueKind == JsonValueKind.Number && t.TryGetInt64(out var unix) && unix > 0
                ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
                : (DateTime?)null;

            items.Add(new SteamAchievement(
                api,
                // Falls back to the api name so a game with no localised strings still
                // shows something identifiable rather than a blank row.
                Text(a, "name") ?? api,
                Text(a, "description"),
                achieved,
                achieved ? unlockedAt : null,
                null));
        }

        return items.Count == 0
            ? AchievementSummary.None
            : new AchievementSummary(items.Count(i => i.Unlocked), items.Count, items);
    }

    /// <summary>Global unlock percentage per achievement api-name. Needs no API key.</summary>
    public static Dictionary<string, double> ParseGlobalPercentages(string json)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("achievementpercentages", out var wrap) ||
            !wrap.TryGetProperty("achievements", out var list) ||
            list.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var a in list.EnumerateArray())
        {
            var name = Text(a, "name");
            if (name == null || !a.TryGetProperty("percent", out var p)) continue;

            // Steam has sent this as both a number and a string over the years.
            double? percent = p.ValueKind switch
            {
                JsonValueKind.Number when p.TryGetDouble(out var d) => d,
                JsonValueKind.String when double.TryParse(p.GetString(),
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var d) => d,
                _ => null,
            };
            if (percent != null) result[name] = percent.Value;
        }
        return result;
    }

    /// <summary>Folds rarity into a summary that was parsed without it.</summary>
    public static AchievementSummary WithRarity(
        AchievementSummary summary, IReadOnlyDictionary<string, double> percentages)
    {
        if (!summary.Any || percentages.Count == 0) return summary;

        var merged = summary.Achievements
            .Select(a => percentages.TryGetValue(a.ApiName, out var p) ? a with { GlobalPercent = p } : a)
            .ToList();
        return summary with { Achievements = merged };
    }

    static string? Text(JsonElement el, string property) =>
        el.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String &&
        v.GetString() is { Length: > 0 } s
            ? s
            : null;
}
