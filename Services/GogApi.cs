using System.Text.Json;

namespace Cogas.Services;

/// <summary>
/// GOG's embed API with the public Galaxy client credentials (the same flow
/// Heroic and lgogdownloader use): the user logs in in their browser, lands on
/// a page whose URL carries ?code=..., and pastes that here.
/// </summary>
public sealed class GogApi
{
    const string ClientId = "46899977096215655";
    const string ClientSecret = "9d85c43b1482497dbbce61f6e4aa173a433796eeae2ca8c5f6129f2dc4de46d9";
    const string RedirectUri = "https://embed.gog.com/on_login_success?origin=client";

    public const string LoginUrl =
        "https://auth.gog.com/auth?client_id=" + ClientId +
        "&redirect_uri=https%3A%2F%2Fembed.gog.com%2Fon_login_success%3Forigin%3Dclient" +
        "&response_type=code&layout=client2";

    /// <summary>Accepts a raw code or the full redirect URL the user landed on.</summary>
    public static string? ExtractCode(string input)
    {
        input = input.Trim();
        if (input.Length == 0) return null;
        var idx = input.IndexOf("code=", StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            var code = input[(idx + 5)..];
            var amp = code.IndexOf('&');
            if (amp >= 0) code = code[..amp];
            return Uri.UnescapeDataString(code);
        }
        return input.Length > 10 && !input.Contains(' ') ? input : null;
    }

    public Task<(string Access, string Refresh)> ExchangeCodeAsync(string code) => TokenAsync(
        $"grant_type=authorization_code&client_id={ClientId}&client_secret={ClientSecret}" +
        $"&code={Uri.EscapeDataString(code)}&redirect_uri={Uri.EscapeDataString(RedirectUri)}");

    public Task<(string Access, string Refresh)> RefreshAsync(string refreshToken) => TokenAsync(
        $"grant_type=refresh_token&client_id={ClientId}&client_secret={ClientSecret}" +
        $"&refresh_token={Uri.EscapeDataString(refreshToken)}");

    static async Task<(string, string)> TokenAsync(string query)
    {
        using var resp = await Http.Client.GetAsync("https://auth.gog.com/token?" + query).ConfigureAwait(false);
        var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"GOG auth failed ({(int)resp.StatusCode}). Try reconnecting in Settings.");
        using var doc = JsonDocument.Parse(json);
        return (doc.RootElement.GetProperty("access_token").GetString()!,
                doc.RootElement.GetProperty("refresh_token").GetString()!);
    }

    public async Task<List<(string Id, string Title, string? Cover)>> GetOwnedAsync(string accessToken)
    {
        var result = new List<(string, string, string?)>();
        for (var page = 1; page <= 50; page++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"https://embed.gog.com/account/getFilteredProducts?mediaType=1&page={page}");
            req.Headers.Authorization = new("Bearer", accessToken);
            using var resp = await Http.Client.SendAsync(req).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();
            var json = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            var (items, totalPages) = ParseOwnedPage(json);
            result.AddRange(items);
            if (page >= totalPages) break;
        }
        return result;
    }

    public static (List<(string Id, string Title, string? Cover)> Items, int TotalPages) ParseOwnedPage(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var totalPages = root.TryGetProperty("totalPages", out var tp) && tp.ValueKind == JsonValueKind.Number
            ? tp.GetInt32() : 1;

        var items = new List<(string, string, string?)>();
        if (root.TryGetProperty("products", out var products) && products.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in products.EnumerateArray())
            {
                var id = p.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.Number
                    ? idEl.GetRawText() : null;
                var title = p.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String
                    ? t.GetString() : null;
                if (id == null || string.IsNullOrWhiteSpace(title)) continue;

                string? cover = null;
                if (p.TryGetProperty("image", out var img) && img.ValueKind == JsonValueKind.String)
                {
                    var u = img.GetString()!;
                    cover = (u.StartsWith("//") ? "https:" + u : u) + ".jpg";
                }
                items.Add((id, title, cover));
            }
        }
        return (items, totalPages);
    }
}
