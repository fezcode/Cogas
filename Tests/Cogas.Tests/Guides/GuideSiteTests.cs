using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Cogas.Services.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuideSiteTests
{
    sealed class Fake : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, string Url, string? Auth, string? ContentType, byte[] Body)> Asked = new();
        public Func<HttpRequestMessage, HttpResponseMessage> Answer = _ => new HttpResponseMessage(HttpStatusCode.OK);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content != null ? await request.Content.ReadAsByteArrayAsync(ct) : Array.Empty<byte>();
            Asked.Add((request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.ToString(), body));
            return Answer(request);
        }
    }

    static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    static (GuideSite Site, Fake Http) New(string address = "https://cogas.fezcode.studio")
    {
        var fake = new Fake();
        return (new GuideSite(GuideSite.ParseAddress(address)!, fake), fake);
    }

    [Theory]
    [InlineData("https://cogas.fezcode.studio", "https://cogas.fezcode.studio/")]
    [InlineData("https://cogas.fezcode.studio/", "https://cogas.fezcode.studio/")]
    [InlineData("http://127.0.0.1:8799", "http://127.0.0.1:8799/")]
    [InlineData("http://localhost:8799", "http://localhost:8799/")]
    public void ASiteAddressIsHttpsOrThisComputer(string given, string expected) =>
        Assert.Equal(expected, GuideSite.ParseAddress(given)!.ToString());

    [Theory]
    [InlineData("http://cogas.fezcode.studio")]
    [InlineData("http://192.168.1.5:8799")]
    [InlineData("ftp://cogas.fezcode.studio")]
    [InlineData("https://user:pw@cogas.fezcode.studio")]
    [InlineData("https://cogas.fezcode.studio/some/path")]
    [InlineData("not an address")]
    [InlineData("")]
    public void AnyOtherAddressIsRefused(string given) => Assert.Null(GuideSite.ParseAddress(given));

    [Fact]
    public void TheSignInPageIsAskedWithTheChallengeAndTheLoopbackAddress()
    {
        var (site, _) = New();
        var url = new Uri(site.AuthorizeUrl("http://127.0.0.1:5123/callback", "chal", "st8", "Cogas on DESK & TOP"));
        Assert.Equal("https://cogas.fezcode.studio/oauth/authorize", url.GetLeftPart(UriPartial.Path));
        var q = System.Web.HttpUtility.ParseQueryString(url.Query);
        Assert.Equal("code", q["response_type"]);
        Assert.Equal("cogas-desktop", q["client_id"]);
        Assert.Equal("http://127.0.0.1:5123/callback", q["redirect_uri"]);
        Assert.Equal("chal", q["code_challenge"]);
        Assert.Equal("S256", q["code_challenge_method"]);
        Assert.Equal("st8", q["state"]);
        Assert.Equal("Cogas on DESK & TOP", q["device_name"]);
    }

    [Fact]
    public async Task TheCodeIsTradedForATokenInTheBodyNeverInTheAddress()
    {
        var (site, http) = New();
        http.Answer = _ => Json(HttpStatusCode.OK, "{\"access_token\":\"tok123\",\"token_type\":\"Bearer\"}");

        var token = await site.TokenAsync("the-code", "the-verifier", "http://127.0.0.1:5123/callback");

        Assert.Equal("tok123", token);
        var asked = Assert.Single(http.Asked);
        Assert.Equal(HttpMethod.Post, asked.Method);
        Assert.Equal("https://cogas.fezcode.studio/oauth/token", asked.Url);
        var form = System.Web.HttpUtility.ParseQueryString(Encoding.UTF8.GetString(asked.Body));
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal("cogas-desktop", form["client_id"]);
        Assert.Equal("the-code", form["code"]);
        Assert.Equal("the-verifier", form["code_verifier"]);
        Assert.Equal("http://127.0.0.1:5123/callback", form["redirect_uri"]);
    }

    [Fact]
    public async Task ARefusedCodeIsASiteError()
    {
        var (site, http) = New();
        http.Answer = _ => Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}");
        var ex = await Assert.ThrowsAsync<SiteException>(() => site.TokenAsync("c", "v", "http://127.0.0.1:1/callback"));
        Assert.Equal("invalid_grant", ex.Code);
    }

    [Fact]
    public async Task WhoIsSignedInIsReadWithTheToken()
    {
        var (site, http) = New();
        http.Answer = _ => Json(HttpStatusCode.OK, "{\"id\":\"u_abcdefghijkl\",\"username\":\"fez\",\"name\":\"Fez Code\"}");

        var me = await site.MeAsync("tok123");

        Assert.Equal(new SiteAccount("u_abcdefghijkl", "fez", "Fez Code"), me);
        Assert.Equal("https://cogas.fezcode.studio/api/v1/me", http.Asked[0].Url);
        Assert.Equal("Bearer tok123", http.Asked[0].Auth);
    }

    [Fact]
    public async Task PublishingSendsThePackageAsAZipAndReadsWhereItWent()
    {
        var (site, http) = New();
        http.Answer = _ => Json(HttpStatusCode.Created,
            "{\"id\":\"7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11\",\"revision\":2,\"url\":\"https://cogas.fezcode.studio/g/7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11\",\"published\":\"2026-12-20T10:00:00Z\"}");

        var result = await site.PublishAsync("tok123", new byte[] { 1, 2, 3 });

        Assert.Equal(2, result.Revision);
        Assert.Equal("https://cogas.fezcode.studio/g/7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11", result.Url);
        Assert.Equal(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc), result.Published);
        var asked = Assert.Single(http.Asked);
        Assert.Equal(HttpMethod.Post, asked.Method);
        Assert.Equal("https://cogas.fezcode.studio/api/v1/guides", asked.Url);
        Assert.Equal("application/zip", asked.ContentType);
        Assert.Equal("Bearer tok123", asked.Auth);
        Assert.Equal(new byte[] { 1, 2, 3 }, asked.Body);
    }

    [Fact]
    public async Task ARefusalCarriesTheSitesCodeWordsFileAndLatestRevision()
    {
        var (site, http) = New();
        http.Answer = _ => Json(HttpStatusCode.Conflict,
            "{\"error\":{\"code\":\"behind\",\"message\":\"This guide is at revision 4 on the site; your copy is based on 3.\",\"details\":{\"latest\":4,\"path\":\"guide.piml\",\"line\":7}}}");

        var ex = await Assert.ThrowsAsync<SiteException>(() => site.PublishAsync("tok123", new byte[] { 1 }));

        Assert.Equal("behind", ex.Code);
        Assert.Equal(409, ex.Status);
        Assert.Equal(4, ex.Latest);
        Assert.Equal("guide.piml", ex.File);
        Assert.Equal("This guide is at revision 4 on the site; your copy is based on 3.", ex.Message);
    }

    [Fact]
    public async Task ABusySiteSaysHowLongToWait()
    {
        var (site, http) = New();
        http.Answer = _ =>
        {
            var r = Json(HttpStatusCode.TooManyRequests, "{\"error\":{\"code\":\"rate_limited\",\"message\":\"Too many uploads today.\"}}");
            r.Headers.TryAddWithoutValidation("Retry-After", "120");
            return r;
        };
        var ex = await Assert.ThrowsAsync<SiteException>(() => site.PublishAsync("tok123", new byte[] { 1 }));
        Assert.Equal(TimeSpan.FromSeconds(120), ex.RetryAfter);
    }

    [Fact]
    public async Task ABriefBusyAnswerToAnUploadIsRetriedByItself()
    {
        var (site, http) = New();
        site.Wait = (_, _) => Task.CompletedTask;
        var busy = 2;
        http.Answer = _ =>
        {
            if (busy-- > 0)
            {
                var r = Json(HttpStatusCode.TooManyRequests, "{\"error\":{\"code\":\"rate_limited\",\"message\":\"Busy.\"}}");
                r.Headers.TryAddWithoutValidation("Retry-After", "5");
                return r;
            }
            return Json(HttpStatusCode.Created, "{\"id\":\"x\",\"revision\":1,\"url\":\"https://cogas.fezcode.studio/g/x\",\"published\":\"2026-12-20T10:00:00Z\"}");
        };

        var result = await site.PublishAsync("tok123", new byte[] { 1, 2, 3 });

        Assert.Equal(1, result.Revision);
        Assert.Equal(3, http.Asked.Count);
        Assert.All(http.Asked, a => Assert.Equal(new byte[] { 1, 2, 3 }, a.Body));
    }

    [Fact]
    public async Task ABusySiteThatStaysBusyIsReportedAfterAFewTries()
    {
        var (site, http) = New();
        site.Wait = (_, _) => Task.CompletedTask;
        http.Answer = _ =>
        {
            var r = Json(HttpStatusCode.TooManyRequests, "{\"error\":{\"code\":\"rate_limited\",\"message\":\"Busy.\"}}");
            r.Headers.TryAddWithoutValidation("Retry-After", "5");
            return r;
        };
        await Assert.ThrowsAsync<SiteException>(() => site.PublishAsync("tok123", new byte[] { 1 }));
        Assert.Equal(4, http.Asked.Count);
    }

    [Fact]
    public async Task AnAnswerThatIsNotTheSitesJsonStillBecomesAPlainError()
    {
        var (site, http) = New();
        http.Answer = _ => new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("<html>502</html>") };
        var ex = await Assert.ThrowsAsync<SiteException>(() => site.MeAsync("tok123"));
        Assert.Equal(502, ex.Status);
        Assert.DoesNotContain("tok123", ex.Message);
        Assert.DoesNotContain("<html>", ex.Message);
    }

    [Fact]
    public async Task ASiteThatCannotBeReachedIsASiteErrorToo()
    {
        var (site, http) = New();
        http.Answer = _ => throw new HttpRequestException("No such host is known.");
        var ex = await Assert.ThrowsAsync<SiteException>(() => site.MeAsync("tok123"));
        Assert.Equal("unreachable", ex.Code);
    }

    [Fact]
    public async Task UnpublishPublishAgainAndRevokeArePostsWithTheToken()
    {
        var (site, http) = New();
        http.Answer = _ => new HttpResponseMessage(HttpStatusCode.NoContent);
        var id = Guid.Parse("7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11");

        await site.UnpublishAsync("tok123", id);
        await site.PublishAgainAsync("tok123", id);
        await site.RevokeAsync("tok123");

        Assert.Equal(new[]
        {
            "https://cogas.fezcode.studio/api/v1/guides/7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/unpublish",
            "https://cogas.fezcode.studio/api/v1/guides/7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/publish",
            "https://cogas.fezcode.studio/oauth/revoke",
        }, http.Asked.Select(a => a.Url));
        Assert.All(http.Asked, a => Assert.Equal(HttpMethod.Post, a.Method));
        Assert.All(http.Asked, a => Assert.Equal("Bearer tok123", a.Auth));
    }

    [Fact]
    public async Task AGuidesLatestRevisionIsReadWithoutAnAccountAndGoneMeansNull()
    {
        var (site, http) = New();
        var id = Guid.Parse("7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11");
        http.Answer = _ => Json(HttpStatusCode.OK, "{\"id\":\"7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11\",\"title\":\"T\",\"revision\":5,\"url\":\"https://cogas.fezcode.studio/g/x\",\"revisions\":[]}");

        var guide = await site.GuideAsync(id);

        Assert.Equal(5, guide!.Revision);
        Assert.Equal("https://cogas.fezcode.studio/g/x", guide.Url);
        Assert.Null(http.Asked[0].Auth);
        Assert.Equal("https://cogas.fezcode.studio/api/v1/guides/7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11", http.Asked[0].Url);

        http.Answer = _ => Json(HttpStatusCode.Gone, "{\"error\":{\"code\":\"gone\",\"message\":\"Gone.\"}}");
        Assert.Null(await site.GuideAsync(id));
    }

    [Fact]
    public async Task ARevisionsPackageIsDownloadedAsBytesAndAnOversizedOneIsRefused()
    {
        var (site, http) = New();
        var id = Guid.Parse("7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11");
        http.Answer = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 9, 8, 7 }) };

        Assert.Equal(new byte[] { 9, 8, 7 }, await site.PackageAsync(id, 4));
        Assert.Equal("https://cogas.fezcode.studio/api/v1/guides/7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/revisions/4/package", http.Asked[0].Url);

        http.Answer = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[2000]) };
        await Assert.ThrowsAsync<SiteException>(() => site.PackageAsync(id, 4, maxBytes: 1000));
    }

    sealed class Breaking : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("The connection was cut.");
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }

    [Fact]
    public async Task AnAnswerCutOffHalfWayIsASiteError()
    {
        var (site, http) = New();
        http.Answer = _ => new HttpResponseMessage(HttpStatusCode.Created) { Content = new StreamContent(new Breaking()) };
        Assert.Equal("unreachable", (await Assert.ThrowsAsync<SiteException>(() => site.PublishAsync("tok123", new byte[] { 1 }))).Code);
        Assert.Equal("unreachable", (await Assert.ThrowsAsync<SiteException>(() => site.PackageAsync(Guid.NewGuid(), 1))).Code);
    }

    [Fact]
    public async Task AnAnswerFarLargerThanAnyRealOneIsNotReadToTheEnd()
    {
        var (site, http) = New();
        http.Answer = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[3_000_000]) };
        var ex = await Assert.ThrowsAsync<SiteException>(() => site.MeAsync("tok123"));
        Assert.Equal("bad_answer", ex.Code);
    }

    [Fact]
    public async Task TheTokenNeverFollowsARedirectToAnotherAddress()
    {
        // A real listener on this PC that redirects to a second one, which records what reaches it.
        using var elsewhere = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        elsewhere.Start();
        var otherPort = ((IPEndPoint)elsewhere.LocalEndpoint).Port;
        var reached = elsewhere.AcceptTcpClientAsync();
        using var redirector = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        redirector.Start();
        var port = ((IPEndPoint)redirector.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            using var c = await redirector.AcceptTcpClientAsync();
            var s = c.GetStream();
            var buf = new byte[4096];
            await s.ReadAsync(buf);
            var answer = Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{otherPort}/api/v1/me\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await s.WriteAsync(answer);
        });

        var site = new GuideSite(GuideSite.ParseAddress($"http://127.0.0.1:{port}")!);
        var ex = await Assert.ThrowsAsync<SiteException>(() => site.MeAsync("secret-token"));

        Assert.Equal(302, ex.Status);
        Assert.False(reached.Wait(300), "the request was followed to the other address");
    }

    // ---- sign-in pieces ----

    [Fact]
    public void ThePkceChallengeIsTheSha256OfTheVerifier()
    {
        var (verifier, challenge) = SiteSignIn.Pkce();
        Assert.InRange(verifier.Length, 43, 128);
        Assert.Matches("^[A-Za-z0-9_-]+$", verifier);
        var expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, challenge);
        Assert.NotEqual(verifier, SiteSignIn.Pkce().Verifier);
    }

    static async Task<(int Status, string Body)> Get(string url)
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(url);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TheListenerHandsBackTheCodeThatComesWithItsState()
    {
        using var listener = new LoopbackListener();
        Assert.Equal($"http://127.0.0.1:{listener.Port}/callback", listener.RedirectUri);
        var waiting = listener.WaitForCodeAsync("right-state", TimeSpan.FromSeconds(10), CancellationToken.None);

        var (status, body) = await Get(listener.RedirectUri + "?code=abc%2B1&state=right-state");

        Assert.Equal(200, status);
        Assert.Contains("close this tab", body);
        Assert.Equal("abc+1", await waiting);
    }

    [Fact]
    public async Task AWrongStateIsTurnedAwayAndTheListenerKeepsWaiting()
    {
        using var listener = new LoopbackListener();
        var waiting = listener.WaitForCodeAsync("right-state", TimeSpan.FromSeconds(10), CancellationToken.None);

        var (status, _) = await Get(listener.RedirectUri + "?code=evil&state=wrong");
        Assert.Equal(400, status);
        Assert.False(waiting.IsCompleted);
        Assert.Equal(404, (await Get($"http://127.0.0.1:{listener.Port}/favicon.ico")).Status);

        await Get(listener.RedirectUri + "?code=good&state=right-state");
        Assert.Equal("good", await waiting);
    }

    [Fact]
    public async Task ARefusalOnTheSiteEndsTheWaitWithItsReason()
    {
        using var listener = new LoopbackListener();
        var waiting = listener.WaitForCodeAsync("s", TimeSpan.FromSeconds(10), CancellationToken.None);
        await Get(listener.RedirectUri + "?error=access_denied&state=s");
        var ex = await Assert.ThrowsAsync<SiteException>(() => waiting);
        Assert.Equal("access_denied", ex.Code);
    }

    [Fact]
    public async Task TheWaitEndsWhenTimeRunsOutOrItIsCancelled()
    {
        using (var listener = new LoopbackListener())
            await Assert.ThrowsAsync<TimeoutException>(() => listener.WaitForCodeAsync("s", TimeSpan.FromMilliseconds(150), CancellationToken.None));

        using (var listener = new LoopbackListener())
        {
            using var cancel = new CancellationTokenSource(150);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listener.WaitForCodeAsync("s", TimeSpan.FromSeconds(10), cancel.Token));
        }
    }

    [Fact]
    public async Task AVisitorThatSendsNothingDoesNotBlockTheRealOne()
    {
        using var listener = new LoopbackListener();
        var waiting = listener.WaitForCodeAsync("s", TimeSpan.FromSeconds(10), CancellationToken.None);
        using var idle = new TcpClient();
        await idle.ConnectAsync(IPAddress.Loopback, listener.Port);

        await Get(listener.RedirectUri + "?code=ok&state=s");
        Assert.Equal("ok", await waiting);
    }
}
