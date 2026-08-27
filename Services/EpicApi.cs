using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Cogas.Services;

/// <summary>
/// Epic account/library access via the launcher's public client credentials —
/// the same authorization-code flow Legendary and Heroic use: the user opens
/// the login URL, and pastes back the JSON blob (or code) the page shows.
/// </summary>
public sealed class EpicApi
{
    /// <summary>The weekly giveaway feed. Unauthenticated and account-free, unlike
    /// everything else in this class — it is the store's public promotions banner.</summary>
    public async Task<List<Cogas.Models.EpicFreeGame>> FreeGamesAsync(string country)
    {
        var url = "https://store-site-backend-static.ak.epicgames.com/freeGamesPromotions" +
                  $"?locale=en-US&country={Uri.EscapeDataString(country)}&allowCountries={Uri.EscapeDataString(country)}";
        return Cogas.Models.EpicFreeGames.Parse(await Http.Client.GetStringAsync(url).ConfigureAwait(false));
    }

    const string ClientId = "34a02cf8f4414e29b15921876da36f9a"; // launcherAppClient2 (public knowledge)
    const string ClientSecret = "daafbccc737745039dffe53d94fc76cf";
    const string TokenUrl = "https://account-public-service-prod03.ol.epicgames.com/account/api/oauth/token";

    public const string LoginUrl =
        "https://www.epicgames.com/id/api/redirect?clientId=" + ClientId + "&responseType=code";

    /// <summary>Accepts the JSON blob from the redirect page, a ?code= URL, or the raw code.</summary>
    public static string? ExtractCode(string input)
    {
        input = input.Trim();
        if (input.Length == 0) return null;
        if (input.StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(input);
                if (doc.RootElement.TryGetProperty("authorizationCode", out var ac) &&
                    ac.ValueKind == JsonValueKind.String)
                    return ac.GetString();
            }
            catch
            {
                return null;
            }
        }
        var idx = input.IndexOf("code=", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            var code = input[(idx + 5)..];
            var amp = code.IndexOf('&');
            if (amp >= 0) code = code[..amp];
            return code;
        }
        return input.Length >= 32 && !input.Contains(' ') ? input : null;
    }

    public Task<(string Access, string Refresh)> ExchangeAuthCodeAsync(string code) => TokenAsync(new()
    {
        ["grant_type"] = "authorization_code",
        ["code"] = code,
        ["token_type"] = "eg1",
    });

    public Task<(string Access, string Refresh)> RefreshAsync(string refresh) => TokenAsync(new()
    {
        ["grant_type"] = "refresh_token",
        ["refresh_token"] = refresh,
        ["token_type"] = "eg1",
    });

    static async Task<(string, string)> TokenAsync(Dictionary<string, string> form)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, TokenUrl)
        {
            Content = new FormUrlEncodedContent(form),
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}")));
        using var resp = await Http.Client.SendAsync(req).ConfigureAwait(false);
        var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Epic auth failed ({(int)resp.StatusCode}). Try reconnecting in Settings.");
        using var doc = JsonDocument.Parse(json);
        return (doc.RootElement.GetProperty("access_token").GetString()!,
                doc.RootElement.GetProperty("refresh_token").GetString()!);
    }

    public async Task<List<(string Namespace, string CatalogItemId, string AppName)>> GetLibraryItemsAsync(string access)
    {
        var result = new List<(string, string, string)>();
        string? cursor = null;
        for (var i = 0; i < 50; i++)
        {
            var url = "https://library-service.live.use1a.on.epicgames.com/library/api/public/items?includeMetadata=true"
                      + (cursor != null ? "&cursor=" + Uri.EscapeDataString(cursor) : "");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            using var resp = await Http.Client.SendAsync(req).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            var (items, next) = ParseLibraryPage(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
            result.AddRange(items);
            if (string.IsNullOrEmpty(next)) break;
            cursor = next;
        }
        return result;
    }

    public static (List<(string Namespace, string CatalogItemId, string AppName)> Items, string? NextCursor) ParseLibraryPage(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var items = new List<(string, string, string)>();
        if (doc.RootElement.TryGetProperty("records", out var records) && records.ValueKind == JsonValueKind.Array)
        {
            foreach (var rec in records.EnumerateArray())
            {
                string? S(string n) =>
                    rec.TryGetProperty(n, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;
                var ns = S("namespace");
                var item = S("catalogItemId");
                var app = S("appName");
                if (ns is null or "ue" || item == null || app == null) continue; // "ue" = Unreal Engine assets
                items.Add((ns, item, app));
            }
        }
        string? next =
            doc.RootElement.TryGetProperty("responseMetadata", out var meta) &&
            meta.ValueKind == JsonValueKind.Object &&
            meta.TryGetProperty("nextCursor", out var nc) && nc.ValueKind == JsonValueKind.String
                ? nc.GetString() : null;
        return (items, next);
    }

    public async Task<Dictionary<string, (string Title, string? Cover, bool IsGame)>> GetCatalogItemsAsync(
        string access, string ns, IEnumerable<string> ids)
    {
        var result = new Dictionary<string, (string, string?, bool)>();
        foreach (var chunk in ids.Chunk(20))
        {
            var url = $"https://catalog-public-service-prod06.ol.epicgames.com/catalog/api/shared/namespace/{ns}/bulk/items?"
                      + string.Join("&", chunk.Select(i => "id=" + i))
                      + "&country=US&locale=en-US&includeMainGameDetails=true";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            using var resp = await Http.Client.SendAsync(req).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) continue; // some namespaces 403; skip rather than fail the sync
            foreach (var kv in ParseCatalogItems(await resp.Content.ReadAsStringAsync().ConfigureAwait(false)))
                result[kv.Key] = kv.Value;
        }
        return result;
    }

    public static Dictionary<string, (string Title, string? Cover, bool IsGame)> ParseCatalogItems(string json)
    {
        var result = new Dictionary<string, (string, string?, bool)>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;

        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            var el = prop.Value;
            if (el.ValueKind != JsonValueKind.Object) continue;
            var title = el.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            if (string.IsNullOrWhiteSpace(title)) continue;

            var isGame = true;
            if (el.TryGetProperty("mainGameItem", out var mg) && mg.ValueKind == JsonValueKind.Object)
                isGame = false; // DLC
            if (el.TryGetProperty("categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
            {
                var paths = cats.EnumerateArray()
                    .Select(c => c.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null)
                    .Where(p => p != null)
                    .ToList();
                if (paths.Count > 0 && !paths.Any(p => p!.Contains("games") || p!.Contains("applications")))
                    isGame = false;
            }

            string? cover = null;
            if (el.TryGetProperty("keyImages", out var imgs) && imgs.ValueKind == JsonValueKind.Array)
            {
                foreach (var want in new[] { "DieselGameBoxTall", "OfferImageTall", "DieselGameBox", "Thumbnail" })
                {
                    foreach (var img in imgs.EnumerateArray())
                    {
                        if (img.TryGetProperty("type", out var ty) && ty.ValueKind == JsonValueKind.String &&
                            ty.GetString() == want &&
                            img.TryGetProperty("url", out var u) && u.ValueKind == JsonValueKind.String)
                        {
                            cover = u.GetString();
                            break;
                        }
                    }
                    if (cover != null) break;
                }
            }
            result[prop.Name] = (title, cover, isGame);
        }
        return result;
    }
}
