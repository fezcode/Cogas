using System.Text.Json;

namespace Cogas.Services;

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

    public async Task<List<(string AppId, string Title)>> GetOwnedGamesAsync(string apiKey, string steamId64)
    {
        var url = "https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/" +
                  $"?key={Uri.EscapeDataString(apiKey)}&steamid={Uri.EscapeDataString(steamId64)}" +
                  "&include_appinfo=1&include_played_free_games=1&format=json";
        var json = await Http.Client.GetStringAsync(url).ConfigureAwait(false);
        return ParseOwnedGames(json);
    }

    public static List<(string AppId, string Title)> ParseOwnedGames(string json)
    {
        var result = new List<(string, string)>();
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
            result.Add((idEl.GetRawText(), name));
        }
        return result;
    }

    public static string CoverFor(string appId) =>
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg";
}
