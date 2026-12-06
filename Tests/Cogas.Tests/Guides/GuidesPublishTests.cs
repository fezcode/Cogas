using System.Net;
using System.Text;
using Cogas.Models;
using Cogas.Models.Guides;
using Cogas.Services;
using Cogas.Services.Guides;
using Cogas.ViewModels;
using Cogas.ViewModels.Guides;
using System.Reactive.Linq;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuidesPublishTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-pub-" + Guid.NewGuid().ToString("N"));
    readonly AppServices _services;
    readonly Site _site = new();
    readonly List<string> _trashed = new();
    const string Address = "https://cogas.fezcode.studio";
    const string Me = "u_abcdefghijkl";
    static readonly GameId Hades = GameId.Parse("wd:Q59756366")!;

    /// <summary>Answers as the site would, as far as these flows go.</summary>
    sealed class Site : HttpMessageHandler
    {
        public readonly List<string> Asked = new();
        public readonly List<byte[]> Uploads = new();
        public Func<HttpRequestMessage, Task<HttpResponseMessage?>?>? Hold;
        public Func<HttpRequestMessage, HttpResponseMessage?>? Instead;
        public int Latest;
        public byte[]? Package;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            Asked.Add(request.Method + " " + path);
            if (Hold?.Invoke(request) is { } held && await held is { } late) return late;
            if (Instead?.Invoke(request) is { } other) return other;
            if (request.Method == HttpMethod.Post && path == "/api/v1/guides")
            {
                Uploads.Add(await request.Content!.ReadAsByteArrayAsync(ct));
                Latest++;
                return Json(HttpStatusCode.Created, $"{{\"id\":\"x\",\"revision\":{Latest},\"url\":\"{Address}/g/x\",\"published\":\"2026-12-20T10:00:00Z\"}}");
            }
            if (request.Method == HttpMethod.Get && path.EndsWith("/package"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Package!) };
            if (request.Method == HttpMethod.Get && path.StartsWith("/api/v1/guides/"))
                return Latest == 0
                    ? Error(HttpStatusCode.NotFound, "not_found", "No such guide.")
                    : Json(HttpStatusCode.OK, $"{{\"revision\":{Latest},\"url\":\"{Address}/g/x\"}}");
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
            new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        public static HttpResponseMessage Error(HttpStatusCode status, string code, string message, string details = "{}") =>
            Json(status, $"{{\"error\":{{\"code\":\"{code}\",\"message\":\"{message}\",\"details\":{details}}}}}");
    }

    public GuidesPublishTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "data"));
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        _services = new AppServices(Path.Combine(_root, "data"));
        _services.GuideAccount = new GuideAccount(_services.Settings, new GuideSite(GuideSite.ParseAddress(Address)!, _site));
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, true); } catch { }
    }

    void Trash(string path)
    {
        _trashed.Add(path);
        if (Directory.Exists(path)) Directory.Delete(path, true);
        else if (File.Exists(path)) File.Delete(path);
    }

    GuideVault Vault => GuideVault.Open(Path.Combine(_root, "docs", "CogasGuidesVault"), Trash);
    VaultGuide OnDisk(VaultGuide guide) => Vault.Scan().Guides.Single(g => g.Id == guide.Id);

    VaultGuide Seed(GameId? game = null)
    {
        var vault = GuideVault.Create(Path.Combine(_root, "docs"), "fezcode", Trash);
        _services.Settings.Set("guides_vault", vault.Root);
        var hades = vault.EnsureGame(game ?? Hades, "Hades", new[] { new StoreListing("steam", "1145360", "Hades") });
        var guide = vault.CreateGuide(hades, "Getting through Elysium", new PlayedOn("steam", "1145360"));
        var bosses = new GuideEntry { Id = "e1", Title = "The twin bosses" };
        guide.Entries.Clear();
        guide.Entries.Add(bosses);
        vault.WriteEntry(guide, bosses, "Both at once.\n");
        vault.SaveGuide(guide);
        return guide;
    }

    void SignIn()
    {
        _services.Settings.SetSecret("guides_site_token|" + Address, "tok123");
        _services.Settings.Set("guides_site_account|" + Address, Me + "\nfez\nFez Code");
        _services.GuideAccount = new GuideAccount(_services.Settings, new GuideSite(GuideSite.ParseAddress(Address)!, _site));
    }

    GuidesViewModel Reading(VaultGuide guide)
    {
        var vm = new GuidesViewModel(_services, () => Array.Empty<LibraryItem>(), Trash, a => a(), _ => { });
        vm.Go(new GuideLocation(guide.Id));
        Assert.True(vm.IsReading);
        return vm;
    }

    [Fact]
    public void AGuideNeverPublishedOffersPublishAndSaysWhatWouldBeSent()
    {
        var vm = Reading(Seed());

        Assert.False(vm.IsPublished);
        Assert.Equal("Publish", vm.PublishButtonText);
        vm.OpenPublishCommand.Execute().Subscribe();

        Assert.True(vm.IsPublishOpen);
        Assert.False(vm.IsSignedIn);
        Assert.False(vm.CanPublish); // nobody is signed in yet
        Assert.Contains("1 entry", vm.PublishSummary);
        Assert.Contains("CC BY-SA 4.0", vm.LicenceText);
    }

    [Fact]
    public async Task PublishingSendsThePackageAndRecordsWhereItWent()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        vm.OpenPublishCommand.Execute().Subscribe();
        Assert.True(vm.CanPublish);

        await vm.PublishAsync();

        var upload = Assert.Single(_site.Uploads);
        using (var zip = new System.IO.Compression.ZipArchive(new MemoryStream(upload)))
        {
            using var reader = new StreamReader(zip.GetEntry("guide.piml")!.Open());
            var piml = reader.ReadToEnd();
            Assert.Contains("(id) " + Me, piml);       // the account is written as the author
            Assert.Contains("(revision) 1", piml);
        }
        var saved = OnDisk(guide);
        Assert.Equal(new GuideOrigin(Address, Address + "/g/x", 1, new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)), saved.Origin);
        Assert.Equal(Me, saved.Author.Id);
        Assert.True(vm.IsPublished);
        Assert.False(vm.CanPublish);
        Assert.Equal("On the site", vm.PublishButtonText);
        Assert.Contains("Published", vm.PublishMessage);
        Assert.Equal(Address + "/g/x", vm.SiteUrl);
        Assert.False(vm.IsPublishing);
    }

    [Fact]
    public async Task AnEditAfterPublishingIsOfferedAsTheNextRevision()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        await vm.PublishAsync();

        vm.EditCommand.Execute().Subscribe();
        vm.EntryBody = "Both at once, and the left one first.";
        vm.DoneCommand.Execute().Subscribe();

        Assert.Equal("Publish changes", vm.PublishButtonText);
        vm.OpenPublishCommand.Execute().Subscribe();
        Assert.True(vm.CanPublish);
        await vm.PublishAsync();

        Assert.Equal(2, _site.Uploads.Count);
        Assert.Equal(2, OnDisk(guide).Origin!.PublishedRevision);
        Assert.Equal(2, OnDisk(guide).Revision);
    }

    [Fact]
    public async Task ProblemsAreListedAndNothingIsSent()
    {
        var guide = Seed(GameId.NewLocal());
        SignIn();
        var vm = Reading(guide);
        vm.OpenPublishCommand.Execute().Subscribe();

        Assert.Contains(vm.PublishProblems, p => p.Contains("Wikidata"));
        Assert.False(vm.CanPublish);
        await vm.PublishAsync();

        Assert.Empty(_site.Uploads);
        Assert.Null(OnDisk(guide).Origin);
    }

    [Fact]
    public async Task ARefusedUploadLeavesTheGuideAsItWasAndShowsTheSitesWords()
    {
        var guide = Seed();
        SignIn();
        var before = File.ReadAllText(Path.Combine(guide.Folder, "guide.piml"));
        _site.Instead = r => r.Method == HttpMethod.Post
            ? Site.Error(HttpStatusCode.UnprocessableEntity, "markdown", "An entry nests lists too deeply.", "{\"path\":\"entries/01-the-twin-bosses.md\"}")
            : null;
        var vm = Reading(guide);

        await vm.PublishAsync();

        Assert.Contains("An entry nests lists too deeply.", vm.PublishMessage);
        Assert.Contains("entries/01-the-twin-bosses.md", vm.PublishMessage);
        Assert.Equal(before, File.ReadAllText(Path.Combine(guide.Folder, "guide.piml")));
        Assert.False(vm.IsPublished);
        Assert.False(vm.IsPublishing);
    }

    [Fact]
    public async Task ASignInTheSiteNoLongerAcceptsIsForgotten()
    {
        var guide = Seed();
        SignIn();
        _site.Instead = r => r.Method == HttpMethod.Post ? Site.Error(HttpStatusCode.Unauthorized, "unauthorized", "Sign in again.") : null;
        var vm = Reading(guide);

        await vm.PublishAsync();

        Assert.False(vm.IsSignedIn);
        Assert.False(_services.GuideAccount.IsSignedIn);
        Assert.Contains("Sign in again", vm.PublishMessage);
    }

    [Fact]
    public async Task ABusySiteSaysWhenToTryAgain()
    {
        var guide = Seed();
        SignIn();
        _site.Instead = r =>
        {
            if (r.Method != HttpMethod.Post) return null;
            var answer = Site.Error(HttpStatusCode.TooManyRequests, "rate_limited", "Thirty uploads a day.");
            answer.Headers.TryAddWithoutValidation("Retry-After", "600");
            return answer;
        };
        var vm = Reading(guide);
        await vm.PublishAsync();
        Assert.Contains("Thirty uploads a day.", vm.PublishMessage);
        Assert.Contains("10 minutes", vm.PublishMessage);
    }

    [Fact]
    public async Task BeingBehindOffersTheSitesRevisionAndTakingItReplacesTheLocalCopy()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        await vm.PublishAsync();

        // A correction is accepted on the site: revision 2 exists there, with other words.
        var theirs = OnDisk(guide);
        Vault.WriteEntry(theirs, theirs.Entries[0], "Both at once. Corrected on the site.\n");
        theirs.Revision = 2;
        Vault.SaveGuide(theirs, touch: false);
        _site.Package = GuidePackage.Build(WithGame(theirs));
        _site.Latest = 2;

        // Meanwhile this PC edits its copy of revision 1 and tries to publish it as 2.
        var mine = OnDisk(guide);
        Vault.WriteEntry(mine, mine.Entries[0], "Both at once. My own edit.\n");
        Vault.SaveGuide(mine);
        _site.Instead = r => r.Method == HttpMethod.Post && r.RequestUri!.AbsolutePath == "/api/v1/guides"
            ? Site.Error(HttpStatusCode.Conflict, "behind", "This guide is at revision 2 on the site.", "{\"latest\":2}")
            : null;
        vm.Reload();
        await vm.PublishAsync();

        Assert.True(vm.HasNewerRevision);
        Assert.Contains("revision 2", vm.NewerRevisionText);

        await vm.GetSiteRevisionAsync();

        var now = OnDisk(guide);
        Assert.Equal(2, now.Revision);
        Assert.Equal(2, now.Origin!.PublishedRevision);
        Assert.Equal("Both at once. Corrected on the site.\n", Vault.ReadEntry(now, now.Entries[0]));
        Assert.Contains(guide.Folder, _trashed);
        Assert.False(vm.HasNewerRevision);
        Assert.True(vm.IsReading);
        Assert.Equal(guide.Id, vm.Guide!.Id);
        Assert.Equal("On the site", vm.PublishButtonText);
    }

    /// <summary>Holds the upload open until the test lets it finish, as a slow connection would.</summary>
    TaskCompletionSource<HttpResponseMessage?> HoldUploads()
    {
        var gate = new TaskCompletionSource<HttpResponseMessage?>();
        _site.Hold = r => r.Method == HttpMethod.Post && r.RequestUri!.AbsolutePath == "/api/v1/guides" ? gate.Task : null;
        return gate;
    }

    [Fact]
    public async Task ComingBackToTheWindowDuringAnUploadDoesNotLoseThePublish()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        var gate = HoldUploads();

        var publishing = vm.PublishAsync();
        Assert.True(vm.IsPublishing);
        vm.ReloadIfChanged(); // what the window does when it comes back to the front
        vm.Reload();
        gate.SetResult(null);
        await publishing;

        Assert.True(vm.IsPublished);
        Assert.Equal("On the site", vm.PublishButtonText);

        // An edit afterwards keeps the record of the publish.
        vm.EditCommand.Execute().Subscribe();
        vm.EntryBody = "Both at once, edited after publishing.";
        vm.DoneCommand.Execute().Subscribe();
        Assert.Equal(1, OnDisk(guide).Origin!.PublishedRevision);
        Assert.Equal(2, OnDisk(guide).Revision);
    }

    [Fact]
    public async Task AGuideCannotBeEditedWhileItIsBeingSent()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        var gate = HoldUploads();

        var publishing = vm.PublishAsync();
        vm.EditCommand.Execute().Subscribe();
        Assert.False(vm.IsEditing);

        gate.SetResult(Site.Error(HttpStatusCode.UnprocessableEntity, "markdown", "Refused."));
        await publishing;
        vm.EditCommand.Execute().Subscribe();
        Assert.True(vm.IsEditing);
    }

    [Fact]
    public async Task ACopyWithNoRecordOfBeingPublishedCanStillTakeTheSitesRevision()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        await vm.PublishAsync();
        _site.Package = GuidePackage.Build(WithGame(OnDisk(guide)));

        // The record is lost (the answer to an upload never arrived, or the file was restored from a backup).
        var copy = OnDisk(guide);
        copy.Origin = null;
        Vault.SaveGuide(copy, touch: false);
        _site.Instead = r => r.Method == HttpMethod.Post && r.RequestUri!.AbsolutePath == "/api/v1/guides"
            ? Site.Error(HttpStatusCode.Conflict, "behind", "This guide is at revision 1 on the site.", "{\"latest\":1}")
            : null;
        var fresh = Reading(guide);
        await fresh.PublishAsync();

        Assert.True(fresh.HasNewerRevision);
        Assert.Contains("revision 1", fresh.NewerRevisionText);
        await fresh.GetSiteRevisionAsync();

        Assert.Equal(1, OnDisk(guide).Origin!.PublishedRevision);
        Assert.False(fresh.HasNewerRevision);
        Assert.Equal("On the site", fresh.PublishButtonText);
    }

    [Fact]
    public void AGuideFileThatListsOnePictureTwiceIsAProblemNotACrash()
    {
        var guide = Seed();
        var file = Path.Combine(guide.Folder, "guide.piml");
        var item = "  > (item)\n    (id) {0}\n    (kind) image\n    (file) media/a.webp\n    (mime) image/webp\n    (width) 10\n    (height) 10\n    (bytes) 4\n    (sha256) 00\n";
        var text = File.ReadAllText(file);
        Assert.Contains("(media) nil", text);
        File.WriteAllText(file, text.Replace("(media) nil", "(media)\n" + string.Format(item, "m1") + string.Format(item, "m2")));
        SignIn();

        var vm = Reading(guide);
        vm.OpenPublishCommand.Execute().Subscribe();

        Assert.Equal(2, vm.Guide!.Media.Count);
        Assert.Contains(vm.PublishProblems, p => p.Contains("media/a.webp") && p.Contains("twice"));
    }

    VaultGuide WithGame(VaultGuide guide)
    {
        guide.Game ??= Vault.Scan().Games.Single();
        return guide;
    }

    [Fact]
    public async Task OpeningAPublishedGuideLooksOnceForANewerRevision()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        await vm.PublishAsync();
        _site.Latest = 3;
        _site.Asked.Clear();

        var fresh = Reading(guide);
        await fresh.SiteCheck;
        fresh.Go(new GuideLocation(guide.Id));
        await fresh.SiteCheck;

        Assert.Single(_site.Asked, a => a == $"GET /api/v1/guides/{guide.IdText}");
        Assert.True(fresh.HasNewerRevision);
        Assert.Contains("revision 3", fresh.NewerRevisionText);
    }

    [Fact]
    public async Task AGuideNeverPublishedIsNotLookedUpAndAnUnreachableSiteIsNotAnError()
    {
        var guide = Seed();
        var vm = Reading(guide);
        await vm.SiteCheck;
        Assert.Empty(_site.Asked);

        SignIn();
        await vm.PublishAsync();
        _site.Instead = _ => throw new HttpRequestException("offline");
        var offline = Reading(guide);
        await offline.SiteCheck;
        Assert.False(offline.HasNewerRevision);
        Assert.False(offline.HasNotice);
    }

    [Fact]
    public async Task UnpublishingAndPublishingAgainAreRecorded()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        await vm.PublishAsync();

        await vm.UnpublishAsync();
        Assert.Contains($"POST /api/v1/guides/{guide.IdText}/unpublish", _site.Asked);
        Assert.True(OnDisk(guide).Origin!.Unpublished);
        Assert.True(vm.IsUnpublished);
        Assert.Equal("Unpublished", vm.PublishButtonText);

        await vm.PublishAgainAsync();
        Assert.Contains($"POST /api/v1/guides/{guide.IdText}/publish", _site.Asked);
        Assert.False(OnDisk(guide).Origin!.Unpublished);
        Assert.False(vm.IsUnpublished);
    }

    [Fact]
    public async Task TheSitesPageOpensInTheBrowser()
    {
        var guide = Seed();
        SignIn();
        var vm = Reading(guide);
        var opened = new List<string>();
        vm.OpenUrl = opened.Add;
        await vm.PublishAsync();

        vm.OpenOnSiteCommand.Execute().Subscribe();

        Assert.Equal(new[] { Address + "/g/x" }, opened);
    }

    [Fact]
    public async Task AGuidePublishedToAnotherSiteIsNotMixedUpWithThisOne()
    {
        var guide = Seed();
        guide.Origin = new GuideOrigin("http://127.0.0.1:8799", "http://127.0.0.1:8799/g/x", 3, DateTime.UtcNow);
        guide.Revision = 3;
        Vault.SaveGuide(guide, touch: false);
        SignIn();

        var vm = Reading(guide);
        await vm.SiteCheck;

        Assert.Empty(_site.Asked);
        vm.OpenPublishCommand.Execute().Subscribe();
        Assert.False(vm.CanPublish);
        Assert.Contains(vm.PublishProblems, p => p.Contains("127.0.0.1:8799"));
    }
}
