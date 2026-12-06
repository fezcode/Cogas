using System.Net;
using System.Text;
using Cogas.Services;
using Cogas.Services.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuideAccountTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-acct-" + Guid.NewGuid().ToString("N"));
    readonly AppServices _services;
    readonly Handler _http = new();

    sealed class Handler : HttpMessageHandler
    {
        public readonly List<string> Asked = new();
        public string? Verifier;
        public HttpStatusCode Me = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            Asked.Add(request.Method + " " + path);
            if (path == "/oauth/token")
            {
                var form = System.Web.HttpUtility.ParseQueryString(await request.Content!.ReadAsStringAsync(ct));
                Verifier = form["code_verifier"];
                return Json(form["code"] == "good-code" ? HttpStatusCode.OK : HttpStatusCode.BadRequest,
                    form["code"] == "good-code" ? "{\"access_token\":\"tok123\",\"token_type\":\"Bearer\"}" : "{\"error\":\"invalid_grant\"}");
            }
            if (path == "/api/v1/me")
                return Json(Me, Me == HttpStatusCode.OK ? "{\"id\":\"u_abcdefghijkl\",\"username\":\"fez\",\"name\":\"Fez Code\"}" : "{\"error\":{\"code\":\"unauthorized\",\"message\":\"No.\"}}");
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        static HttpResponseMessage Json(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    public GuideAccountTests()
    {
        Directory.CreateDirectory(_root);
        _services = new AppServices(_root);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch { }
    }

    GuideAccount New(string address = "https://cogas.fezcode.studio") =>
        new(_services.Settings, new GuideSite(GuideSite.ParseAddress(address)!, _http));

    /// <summary>Stands in for the browser: follows the sign-in address back to the loopback, as the site would.</summary>
    static Action<string> Browser(string code, string? state = null, List<string>? opened = null) => url =>
    {
        opened?.Add(url);
        var q = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
        _ = Task.Run(async () =>
        {
            using var client = new HttpClient();
            await client.GetAsync($"{q["redirect_uri"]}?code={code}&state={Uri.EscapeDataString(state ?? q["state"]!)}");
        });
    };

    [Fact]
    public async Task SigningInOpensTheSitesPageTradesTheCodeAndRemembersWhoItIs()
    {
        var account = New();
        var opened = new List<string>();
        var changed = 0;
        account.Changed += () => changed++;
        Assert.False(account.IsSignedIn);

        var who = await account.SignInAsync(Browser("good-code", opened: opened), CancellationToken.None);

        Assert.Equal("u_abcdefghijkl", who.Id);
        Assert.True(account.IsSignedIn);
        Assert.Equal("tok123", account.Token);
        Assert.Equal(1, changed);
        var url = Assert.Single(opened);
        Assert.StartsWith("https://cogas.fezcode.studio/oauth/authorize?", url);
        var q = System.Web.HttpUtility.ParseQueryString(new Uri(url).Query);
        Assert.StartsWith("http://127.0.0.1:", q["redirect_uri"]);
        Assert.Equal("Cogas on " + Environment.MachineName, q["device_name"]);
        Assert.NotNull(_http.Verifier);
        Assert.NotEqual(_http.Verifier, q["code_challenge"]);

        // Still signed in next time, and the token is not kept as plain text.
        var again = New();
        Assert.Equal(who, again.Account);
        Assert.Equal("tok123", again.Token);
        Assert.StartsWith("enc:", _services.Settings.Get("guides_site_token|https://cogas.fezcode.studio"));
    }

    [Fact]
    public async Task ASignInForOneSiteIsNotUsedForAnother()
    {
        await New("http://127.0.0.1:8799").SignInAsync(Browser("good-code"), CancellationToken.None);
        Assert.False(New().IsSignedIn);
        Assert.True(New("http://127.0.0.1:8799").IsSignedIn);
    }

    [Fact]
    public async Task ACodeTheSiteRefusesLeavesNobodySignedIn()
    {
        var account = New();
        var ex = await Assert.ThrowsAsync<SiteException>(() => account.SignInAsync(Browser("stale-code"), CancellationToken.None));
        Assert.Equal("invalid_grant", ex.Code);
        Assert.False(account.IsSignedIn);
    }

    [Fact]
    public async Task ATokenThatCannotSayWhoItIsIsNotKept()
    {
        _http.Me = HttpStatusCode.Unauthorized;
        var account = New();
        await Assert.ThrowsAsync<SiteException>(() => account.SignInAsync(Browser("good-code"), CancellationToken.None));
        Assert.False(account.IsSignedIn);
        Assert.Null(New().Token);
    }

    [Fact]
    public async Task CancellingTheWaitLeavesNobodySignedIn()
    {
        var account = New();
        using var cancel = new CancellationTokenSource(200);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => account.SignInAsync(_ => { }, cancel.Token));
        Assert.False(account.IsSignedIn);
    }

    [Fact]
    public async Task SigningOutTellsTheSiteAndForgetsEvenWhenTheSiteCannotBeReached()
    {
        var account = New();
        await account.SignInAsync(Browser("good-code"), CancellationToken.None);

        await account.SignOutAsync();

        Assert.Contains("POST /oauth/revoke", _http.Asked);
        Assert.False(account.IsSignedIn);
        Assert.False(New().IsSignedIn);

        var offline = new GuideAccount(_services.Settings, new GuideSite(GuideSite.ParseAddress("http://127.0.0.1:9")!, _http));
        await offline.SignInAsync(Browser("good-code"), CancellationToken.None);
        var dead = new GuideAccount(_services.Settings, new GuideSite(GuideSite.ParseAddress("http://127.0.0.1:9")!, new Throwing()));
        Assert.True(dead.IsSignedIn);
        await dead.SignOutAsync();
        Assert.False(dead.IsSignedIn);
    }

    sealed class Throwing : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("down");
    }
}
