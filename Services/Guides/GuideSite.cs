using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Cogas.Services.Guides;

/// <summary>
/// The site refused, or could not be reached. <see cref="Exception.Message"/> is fit to show:
/// the site's own words when it gave any, never a token or a raw response.
/// </summary>
public sealed class SiteException : Exception
{
    public SiteException(string code, string message, int status = 0) : base(message)
    {
        Code = code;
        Status = status;
    }

    public string Code { get; }
    public int Status { get; }
    public TimeSpan? RetryAfter { get; init; }

    /// <summary>The site's latest revision, when a publish was refused as behind.</summary>
    public int? Latest { get; init; }

    /// <summary>The file in the package the refusal is about.</summary>
    public string? File { get; init; }

    public bool SignedOut => Status == 401;
}

public sealed record SiteAccount(string Id, string Username, string Name);

public sealed record PublishResult(string Id, int Revision, string Url, DateTime Published);

public sealed record SiteGuide(int Revision, string Url);

/// <summary>One guide in a game's list on the site.</summary>
public sealed record SiteGuideSummary(Guid Id, string Title, string? Summary, string Language, string Author,
    int Revision, DateTime Updated, double RatingAverage, int RatingCount, string Url)
{
    public string? AuthorId { get; init; }
}

public sealed record SiteGuideList(List<SiteGuideSummary> Guides, string? Next);

/// <summary>Answers every request as an unreachable site would, without touching the network.</summary>
public sealed class NoSite : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        throw new HttpRequestException("No site is configured.");
}

/// <summary>cogas.fezcode.studio's API (the site's design, sections 14, 17 and 23).</summary>
public sealed class GuideSite
{
    public const string DefaultAddress = "https://cogas.fezcode.studio";
    const string ClientId = "cogas-desktop";
    static readonly TimeSpan Short = TimeSpan.FromSeconds(30);
    static readonly TimeSpan Long = TimeSpan.FromMinutes(30);

    readonly HttpClient _http;

    public GuideSite(Uri address, HttpMessageHandler? handler = null)
    {
        Address = address;
        // Redirects are never followed: the site answers each call itself, and a token or a
        // package must not be carried to an address nobody chose.
        _http = handler != null ? new HttpClient(handler) : new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        _http.Timeout = Timeout.InfiniteTimeSpan; // each call sets its own limit
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Cogas/0.4 (+https://github.com/fezcode/Cogas)");
    }

    public Uri Address { get; }

    /// <summary>The address without its trailing slash, as it is written into a guide's origin.</summary>
    public string AddressText => Address.ToString().TrimEnd('/');

    /// <summary>
    /// A site address is https, or plain http on this computer for trying a local site.
    /// Anything else is refused: a token must never travel in the clear or to a path.
    /// </summary>
    public static Uri? ParseAddress(string? text)
    {
        if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0 || uri.AbsolutePath != "/") return null;
        var local = uri.Host is "127.0.0.1" or "localhost" or "[::1]";
        if (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && local))
            return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/");
        return null;
    }

    public string AuthorizeUrl(string redirectUri, string challenge, string state, string deviceName) =>
        new Uri(Address, "oauth/authorize") +
        "?response_type=code&client_id=" + ClientId +
        "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
        "&code_challenge=" + Uri.EscapeDataString(challenge) +
        "&code_challenge_method=S256" +
        "&state=" + Uri.EscapeDataString(state) +
        "&device_name=" + Uri.EscapeDataString(deviceName);

    public async Task<string> TokenAsync(string code, string verifier, string redirectUri, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Address, "oauth/token"))
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = ClientId,
                ["code"] = code,
                ["code_verifier"] = verifier,
                ["redirect_uri"] = redirectUri,
            }),
        };
        using var doc = await JsonAsync(request, null, Short, ct).ConfigureAwait(false);
        return Text(doc.RootElement, "access_token") ?? throw new SiteException("bad_answer", "The site did not finish the sign-in.");
    }

    public async Task<SiteAccount> MeAsync(string token, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api("me"));
        using var doc = await JsonAsync(request, token, Short, ct).ConfigureAwait(false);
        var id = Text(doc.RootElement, "id") ?? throw new SiteException("bad_answer", "The site did not say who is signed in.");
        var username = Text(doc.RootElement, "username") ?? "";
        return new SiteAccount(id, username, Text(doc.RootElement, "name") ?? username);
    }

    /// <summary>How a retry waits; a test makes it instant.</summary>
    public Func<TimeSpan, CancellationToken, Task> Wait { get; set; } = Task.Delay;

    public async Task<PublishResult> PublishAsync(string token, byte[] package, CancellationToken ct = default)
    {
        // The site answers 429 with a short Retry-After while it is busy with another upload or
        // parse; that is not charged to the day's uploads, so a few patient tries are free.
        JsonDocument doc;
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Api("guides")) { Content = new ByteArrayContent(package) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            try
            {
                doc = await JsonAsync(request, token, Long, ct).ConfigureAwait(false);
                break;
            }
            catch (SiteException ex) when (ex.Status == 429 && attempt < 3 && ex.RetryAfter is { } wait && wait <= TimeSpan.FromSeconds(15))
            {
                await Wait(wait, ct).ConfigureAwait(false);
            }
        }
        using var _ = doc;
        var root = doc.RootElement;
        if (Text(root, "id") is not { } id || Text(root, "url") is not { } url ||
            !root.TryGetProperty("revision", out var revision) || !revision.TryGetInt32(out var number))
            throw new SiteException("bad_answer", "The site took the guide but did not say where it put it.");
        return new PublishResult(id, number, url, Date(Text(root, "published")));
    }

    public Task UnpublishAsync(string token, Guid guide, CancellationToken ct = default) =>
        PostAsync(Api($"guides/{guide:D}/unpublish"), token, ct);

    public Task PublishAgainAsync(string token, Guid guide, CancellationToken ct = default) =>
        PostAsync(Api($"guides/{guide:D}/publish"), token, ct);

    public Task RevokeAsync(string token, CancellationToken ct = default) =>
        PostAsync(new Uri(Address, "oauth/revoke"), token, ct);

    /// <summary>The guide's latest revision on the site, or null when it is not there (or taken down).</summary>
    public async Task<SiteGuide?> GuideAsync(Guid guide, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api($"guides/{guide:D}"));
        try
        {
            using var doc = await JsonAsync(request, null, Short, ct).ConfigureAwait(false);
            var root = doc.RootElement;
            if (!root.TryGetProperty("revision", out var revision) || !revision.TryGetInt32(out var number)) return null;
            return new SiteGuide(number, Text(root, "url") ?? "");
        }
        catch (SiteException ex) when (ex.Status is 404 or 410)
        {
            return null;
        }
    }

    /// <summary>A game's published guides, most recently updated first; <paramref name="cursor"/> continues a list.</summary>
    public async Task<SiteGuideList> GameGuidesAsync(Models.Guides.GameId game, string? cursor = null, CancellationToken ct = default)
    {
        var address = Api($"games/{Uri.EscapeDataString(game.Value).Replace("%3A", ":")}/guides?sort=updated&limit=50" +
                          (cursor != null ? "&cursor=" + Uri.EscapeDataString(cursor) : ""));
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        using var doc = await JsonAsync(request, null, Short, ct).ConfigureAwait(false);
        var list = new List<SiteGuideSummary>();
        if (doc.RootElement.TryGetProperty("guides", out var guides) && guides.ValueKind == JsonValueKind.Array)
        {
            foreach (var g in guides.EnumerateArray())
            {
                if (!Guid.TryParse(Text(g, "id"), out var id) || Text(g, "title") is not { } title) continue;
                if (!g.TryGetProperty("revision", out var r) || r.ValueKind != JsonValueKind.Number || !r.TryGetInt32(out var revision)) continue;
                var author = g.TryGetProperty("author", out var a) ? Text(a, "name") : null;
                var authorId = g.TryGetProperty("author", out var ai) ? Text(ai, "id") : null;
                double average = 0;
                var count = 0;
                if (g.TryGetProperty("rating", out var rating) && rating.ValueKind == JsonValueKind.Object)
                {
                    if (rating.TryGetProperty("average", out var av) && av.ValueKind == JsonValueKind.Number) average = av.GetDouble();
                    if (rating.TryGetProperty("count", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var n)) count = n;
                }
                list.Add(new SiteGuideSummary(id, title, Text(g, "summary"), Text(g, "language") ?? "en", author ?? "",
                    revision, Date(Text(g, "updated")), average, count, Text(g, "url") ?? "") { AuthorId = authorId });
            }
        }
        return new SiteGuideList(list, Text(doc.RootElement, "next_cursor"));
    }

    public async Task<byte[]> PackageAsync(Guid guide, int revision, long maxBytes = GuidePackage.MaxUploadBytes, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Api($"guides/{guide:D}/revisions/{revision}/package"));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Long);
        using var response = await SendAsync(request, null, limit.Token, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw await ErrorAsync(response, limit.Token).ConfigureAwait(false);
        return await ReadAsync(response, maxBytes, limit.Token, ct).ConfigureAwait(false)
               ?? throw new SiteException("too_large", "The site sent a package larger than a guide may be.");
    }

    const int MaxJsonBytes = 1024 * 1024;

    /// <summary>
    /// The body, or null when it is longer than <paramref name="maxBytes"/>: nothing a site sends
    /// is read without a limit. A connection cut half way is the site being unreachable.
    /// </summary>
    async Task<byte[]?> ReadAsync(HttpResponseMessage response, long maxBytes, CancellationToken limited, CancellationToken callers)
    {
        if (response.Content.Headers.ContentLength > maxBytes) return null;
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(limited).ConfigureAwait(false);
            var memory = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer, limited).ConfigureAwait(false)) > 0)
            {
                if (memory.Length + read > maxBytes) return null;
                memory.Write(buffer, 0, read);
            }
            return memory.ToArray();
        }
        catch (OperationCanceledException) when (!callers.IsCancellationRequested)
        {
            throw new SiteException("unreachable", $"{Address.Host} took too long to answer.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new SiteException("unreachable", $"The connection to {Address.Host} was cut before it finished answering.");
        }
    }

    Uri Api(string path) => new(Address, "api/v1/" + path);

    async Task PostAsync(Uri address, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, address);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Short);
        using var response = await SendAsync(request, token, limit.Token, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw await ErrorAsync(response, limit.Token).ConfigureAwait(false);
    }

    async Task<JsonDocument> JsonAsync(HttpRequestMessage request, string? token, TimeSpan timeout, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(timeout);
        using var response = await SendAsync(request, token, limit.Token, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) throw await ErrorAsync(response, limit.Token).ConfigureAwait(false);
        var bytes = await ReadAsync(response, MaxJsonBytes, limit.Token, ct).ConfigureAwait(false)
                    ?? throw new SiteException("bad_answer", "The site answered with far more than it should.", (int)response.StatusCode);
        try
        {
            return JsonDocument.Parse(bytes);
        }
        catch (JsonException)
        {
            throw new SiteException("bad_answer", "The site answered with something Cogas does not understand.", (int)response.StatusCode);
        }
    }

    async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string? token, CancellationToken limited, CancellationToken callers)
    {
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limited).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!callers.IsCancellationRequested)
        {
            throw new SiteException("unreachable", $"{Address.Host} took too long to answer.");
        }
        catch (HttpRequestException)
        {
            throw new SiteException("unreachable", $"{Address.Host} could not be reached. Check the connection and try again.");
        }
    }

    async Task<SiteException> ErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        string? code = null, message = null, file = null;
        int? latest = null;
        try
        {
            var bytes = await ReadAsync(response, 65536, ct, ct).ConfigureAwait(false);
            if (bytes is { Length: > 0 })
            {
                using var doc = JsonDocument.Parse(bytes);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var error))
                {
                    if (error.ValueKind == JsonValueKind.String)
                    {
                        code = error.GetString(); // the OAuth endpoints answer {"error": "invalid_grant"}
                    }
                    else if (error.ValueKind == JsonValueKind.Object)
                    {
                        code = Text(error, "code");
                        message = Text(error, "message");
                        if (error.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Object)
                        {
                            file = Text(details, "path");
                            if (details.TryGetProperty("latest", out var l) && l.TryGetInt32(out var n)) latest = n;
                        }
                    }
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or SiteException or OperationCanceledException)
        {
            // Not the site's JSON (a proxy's page, a cut connection): the status is all there is.
        }

        TimeSpan? retry = response.Headers.RetryAfter?.Delta;
        code ??= status switch { 401 => "unauthorized", 404 => "not_found", 410 => "gone", 429 => "rate_limited", _ => "http_" + status };
        message ??= code switch
        {
            "unauthorized" => "The site no longer accepts this sign-in. Sign in again.",
            "invalid_grant" => "The sign-in was not completed in time. Try again.",
            "rate_limited" => "The site is busy or the day's limit is reached.",
            _ => $"The site answered with an error ({status}).",
        };
        return new SiteException(code, message, status) { RetryAfter = retry, Latest = latest, File = file };
    }

    static string? Text(JsonElement o, string key) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static DateTime Date(string? raw) =>
        DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var v)
            ? v
            : DateTime.UtcNow;
}
