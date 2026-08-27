using System.Text.Json;

namespace Cogas.Services;

/// <summary>
/// One game Steam says the account owns, with the playtime it reports alongside it.
///
/// Playtime is in minutes, as Steam sends it. <see cref="LastPlayedUtc"/> is null for a
/// game that has never been started: Steam encodes that as rtime_last_played 0, which
/// taken literally would date every unplayed game to 1970.
/// </summary>
public sealed record SteamOwnedGame(
    string AppId,
    string Title,
    int PlaytimeMinutes,
    int Playtime2WeeksMinutes,
    DateTime? LastPlayedUtc);

/// <summary>
/// One entry on the account's Steam wishlist. Priority is Steam's hand-ranked order —
/// 1 is the top of the list — and 0 means the user never ranked that game.
/// </summary>
public sealed record SteamWishItem(string AppId, int Priority, DateTime? AddedUtc);

/// <summary>The account behind the API key: who it is, and what level Steam gives it.</summary>
public sealed record SteamPlayer(
    string SteamId,
    string PersonaName,
    string? AvatarUrl,
    string? ProfileUrl,
    int? Level);

public sealed class SteamWebApi
{
    public async Task<string?> ResolveVanityAsync(string apiKey, string vanity)
    {
        var url = "https://api.steampowered.com/ISteamUser/ResolveVanityURL/v1/" +
                  $"?key={Uri.EscapeDataString(apiKey)}&vanityurl={Uri.EscapeDataString(vanity)}";
        var json = await Http.Client.GetStringAsync(url).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("response", out var resp) &&
               resp.TryGetProperty("steamid", out var sid) && sid.ValueKind == JsonValueKind.String
            ? sid.GetString()
            : null;
    }

    public async Task<List<SteamOwnedGame>> GetOwnedGamesAsync(string apiKey, string steamId64)
    {
        var url = "https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/" +
                  $"?key={Uri.EscapeDataString(apiKey)}&steamid={Uri.EscapeDataString(steamId64)}" +
                  "&include_appinfo=1&include_played_free_games=1&format=json";
        var json = await Http.Client.GetStringAsync(url).ConfigureAwait(false);
        return ParseOwnedGames(json);
    }

    public static List<SteamOwnedGame> ParseOwnedGames(string json)
    {
        var result = new List<SteamOwnedGame>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp) ||
            !resp.TryGetProperty("games", out var games) ||
            games.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var g in games.EnumerateArray())
        {
            if (!g.TryGetProperty("appid", out var idEl) || idEl.ValueKind != JsonValueKind.Number) continue;
            var name = g.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(name)) continue;
            result.Add(new SteamOwnedGame(
                idEl.GetRawText(),
                name,
                Minutes(g, "playtime_forever"),
                Minutes(g, "playtime_2weeks"),
                LastPlayed(g)));
        }
        return result;
    }

    static int Minutes(JsonElement game, string property) =>
        game.TryGetProperty(property, out var el) && el.ValueKind == JsonValueKind.Number &&
        el.TryGetInt32(out var v) && v > 0
            ? v
            : 0;

    static DateTime? LastPlayed(JsonElement game) =>
        game.TryGetProperty("rtime_last_played", out var el) && el.ValueKind == JsonValueKind.Number &&
        el.TryGetInt64(out var unix) && unix > 0
            ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
            : null;

    /// <summary>
    /// Name, avatar and level for one account. Two calls, because Steam splits the
    /// profile from the level; the level is optional and a failure there still leaves a
    /// usable card.
    /// </summary>
    public async Task<SteamPlayer?> GetPlayerAsync(string apiKey, string steamId64)
    {
        var url = "https://api.steampowered.com/ISteamUser/GetPlayerSummaries/v2/" +
                  $"?key={Uri.EscapeDataString(apiKey)}&steamids={Uri.EscapeDataString(steamId64)}";
        var player = ParsePlayerSummaries(await Http.Client.GetStringAsync(url).ConfigureAwait(false));
        if (player == null) return null;

        try
        {
            var levelUrl = "https://api.steampowered.com/IPlayerService/GetSteamLevel/v1/" +
                           $"?key={Uri.EscapeDataString(apiKey)}&steamid={Uri.EscapeDataString(steamId64)}";
            var level = ParseSteamLevel(await Http.Client.GetStringAsync(levelUrl).ConfigureAwait(false));
            return player with { Level = level };
        }
        catch
        {
            // The card is worth showing without a level.
            return player;
        }
    }

    public static SteamPlayer? ParsePlayerSummaries(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp) ||
            !resp.TryGetProperty("players", out var players) ||
            players.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var p in players.EnumerateArray())
        {
            var id = Text(p, "steamid");
            var name = Text(p, "personaname");
            if (id == null || name == null) continue;
            // avatarfull is 184px; the smaller ones are too soft for a sidebar card.
            return new SteamPlayer(id, name, Text(p, "avatarfull") ?? Text(p, "avatar"),
                Text(p, "profileurl"), null);
        }
        return null;
    }

    public static int? ParseSteamLevel(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("response", out var resp) &&
               resp.TryGetProperty("player_level", out var lvl) && lvl.ValueKind == JsonValueKind.Number &&
               lvl.TryGetInt32(out var v)
            ? v
            : null;
    }

    static string? Text(JsonElement el, string property) =>
        el.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String &&
        v.GetString() is { Length: > 0 } s
            ? s
            : null;

    /// <summary>
    /// One game's achievements for one player, with rarity folded in.
    ///
    /// Two requests: the player's progress (keyed, and asked with l=english so the
    /// display names come back in the same response) and the global unlock rates, which
    /// need no key. A failure on the second still yields a usable summary.
    /// </summary>
    public async Task<AchievementSummary> GetAchievementsAsync(
        string apiKey, string steamId64, string appId, CancellationToken ct = default)
    {
        var url = "https://api.steampowered.com/ISteamUserStats/GetPlayerAchievements/v1/" +
                  $"?key={Uri.EscapeDataString(apiKey)}&steamid={Uri.EscapeDataString(steamId64)}" +
                  $"&appid={Uri.EscapeDataString(appId)}&l=english";

        AchievementSummary summary;
        try
        {
            summary = SteamAchievements.ParsePlayerAchievements(
                await Http.Client.GetStringAsync(url, ct).ConfigureAwait(false));
        }
        catch (HttpRequestException)
        {
            // Steam answers 400 for a game with no achievements and 403 for a private
            // profile. Neither is exceptional from here.
            return AchievementSummary.None;
        }

        if (!summary.Any) return summary;

        try
        {
            var rarityUrl = "https://api.steampowered.com/ISteamUserStats/" +
                            $"GetGlobalAchievementPercentagesForApp/v2/?gameid={Uri.EscapeDataString(appId)}";
            var percentages = SteamAchievements.ParseGlobalPercentages(
                await Http.Client.GetStringAsync(rarityUrl, ct).ConfigureAwait(false));
            return SteamAchievements.WithRarity(summary, percentages);
        }
        catch
        {
            return summary;
        }
    }

    /// <summary>
    /// The account's wishlist, hand-ranked games first. The service only returns
    /// appids and ranks; whoever displays them resolves names and prices through the
    /// storefront cache, which is why this stays a flat list.
    /// </summary>
    public async Task<List<SteamWishItem>> GetWishlistAsync(string apiKey, string steamId64)
    {
        var url = "https://api.steampowered.com/IWishlistService/GetWishlist/v1/" +
                  $"?key={Uri.EscapeDataString(apiKey)}&steamid={Uri.EscapeDataString(steamId64)}";
        return ParseWishlist(await Http.Client.GetStringAsync(url).ConfigureAwait(false));
    }

    public static List<SteamWishItem> ParseWishlist(string json)
    {
        var result = new List<SteamWishItem>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp) ||
            !resp.TryGetProperty("items", out var items) ||
            items.ValueKind != JsonValueKind.Array)
            return result;

        foreach (var item in items.EnumerateArray())
        {
            if (!item.TryGetProperty("appid", out var id) || id.ValueKind != JsonValueKind.Number) continue;
            var priority = item.TryGetProperty("priority", out var p) && p.ValueKind == JsonValueKind.Number &&
                           p.TryGetInt32(out var rank) && rank > 0
                ? rank
                : 0;
            var added = item.TryGetProperty("date_added", out var d) && d.ValueKind == JsonValueKind.Number &&
                        d.TryGetInt64(out var unix) && unix > 0
                ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
                : (DateTime?)null;
            result.Add(new SteamWishItem(id.GetRawText(), priority, added));
        }

        // Ranked games in the user's own order, then the unranked pile newest-first.
        return result
            .OrderBy(w => w.Priority == 0 ? int.MaxValue : w.Priority)
            .ThenByDescending(w => w.AddedUtc ?? DateTime.MinValue)
            .ToList();
    }

    public static string CoverFor(string appId) =>
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg";
}
