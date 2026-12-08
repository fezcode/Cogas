using System.Net;
using System.Reactive.Linq;
using System.Text;
using Cogas.Models;
using Cogas.Models.Guides;
using Cogas.Services;
using Cogas.Services.Guides;
using Cogas.ViewModels;
using Cogas.ViewModels.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class CommunityGuideTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-com-" + Guid.NewGuid().ToString("N"));
    readonly AppServices _services;
    readonly Site _site = new();
    readonly List<string> _trashed = new();
    const string Address = "https://cogas.fezcode.studio";
    static readonly GameId Hades = GameId.Parse("wd:Q59756366")!;

    sealed class Site : HttpMessageHandler
    {
        public readonly List<string> Asked = new();
        public readonly Dictionary<Guid, (int Revision, string Title, byte[] Package)> Guides = new();
        public bool Down;
        public string AuthorId = "u_other0000001";
        public string? RawItem;
        public TaskCompletionSource? HoldPackage;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            Asked.Add(request.Method + " " + request.RequestUri.PathAndQuery);
            if (Down) throw new HttpRequestException("offline");
            if (path == "/api/v1/games/wd:Q59756366/guides")
            {
                var items = Guides.Select(g =>
                    $"{{\"id\":\"{g.Key:D}\",\"title\":\"{g.Value.Title}\",\"summary\":\"A summary.\",\"language\":\"en\"," +
                    $"\"author\":{{\"id\":\"{AuthorId}\",\"name\":\"Someone Else\"}},\"played_on\":null,\"revision\":{g.Value.Revision}," +
                    $"\"updated\":\"2026-12-01T08:00:00Z\",\"rating\":{{\"average\":4.5,\"count\":2}},\"url\":\"{Address}/g/{g.Key:D}\"}}");
                if (RawItem != null) items = items.Prepend(RawItem);
                return Task.FromResult(Json($"{{\"guides\":[{string.Join(",", items)}],\"next_cursor\":null}}"));
            }
            foreach (var (id, g) in Guides)
            {
                if (path == $"/api/v1/guides/{id:D}/revisions/{g.Revision}/package")
                {
                    var package = g.Package;
                    return (HoldPackage?.Task ?? Task.CompletedTask).ContinueWith(_ =>
                        new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(package) });
                }
                if (path == $"/api/v1/guides/{id:D}")
                    return Task.FromResult(Json($"{{\"revision\":{g.Revision},\"url\":\"{Address}/g/{id:D}\"}}"));
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{\"error\":{\"code\":\"not_found\",\"message\":\"No such thing.\"}}", Encoding.UTF8, "application/json"),
            });
        }

        static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    public CommunityGuideTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "data"));
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        Directory.CreateDirectory(Path.Combine(_root, "theirs"));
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

    GuideVault Mine()
    {
        var vault = GuideVault.Create(Path.Combine(_root, "docs"), "fezcode", Trash);
        _services.Settings.Set("guides_vault", vault.Root);
        return vault;
    }

    /// <summary>A guide someone else wrote and published, as the package the site serves.</summary>
    (Guid Id, byte[] Package) Theirs(string title = "Their Elysium notes", string body = "Stay left.\n", int revision = 1, Guid? id = null)
    {
        var folder = Path.Combine(_root, "theirs", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var vault = GuideVault.Create(folder, "Someone Else", Trash);
        var game = vault.EnsureGame(Hades, "Hades", new[] { new StoreListing("gog", "1", "Hades") });
        var guide = vault.CreateGuide(game, title, new PlayedOn());
        guide.Game = game;
        guide.Author = new GuideAuthor("Someone Else", "u_other0000001");
        guide.Revision = revision;
        var entry = new GuideEntry { Id = "e1", Title = "Opening" };
        guide.Entries.Clear();
        guide.Entries.Add(entry);
        vault.WriteEntry(guide, entry, body);
        vault.SaveGuide(guide, touch: false);
        if (id is { } wanted)
        {
            var file = Path.Combine(guide.Folder, "guide.piml");
            File.WriteAllText(file, File.ReadAllText(file).Replace(guide.IdText, wanted.ToString("D")));
            guide = vault.Scan().Guides.Single();
            guide.Game = game;
        }
        return (guide.Id, GuidePackage.Build(guide));
    }

    static GuideOrigin Origin(Guid id, int revision) => new(Address, $"{Address}/g/{id:D}", revision, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc));

    // ---- the vault ----

    [Fact]
    public void ADownloadedGuideLivesUnderCommunityAndIsMarkedAsNotOurs()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var mine = vault.CreateGuide(game, "My own notes", new PlayedOn());
        var (id, package) = Theirs();

        var added = vault.AddCommunityGuide(game, package, Origin(id, 1), id);

        Assert.True(added.IsCommunity);
        Assert.Equal(Path.Combine(game.Folder, "community"), Path.GetDirectoryName(added.Folder));
        Assert.False(File.Exists(Path.Combine(added.Folder, "game.piml")));

        var scan = vault.Scan();
        var theirs = scan.Guides.Single(g => g.Id == id);
        Assert.True(theirs.IsCommunity);
        Assert.Equal("Someone Else", theirs.Author.Name);
        Assert.Equal(Origin(id, 1), theirs.Origin);
        Assert.Equal("Stay left.\n", vault.ReadEntry(theirs, theirs.Entries[0]));
        Assert.False(scan.Guides.Single(g => g.Id == mine.Id).IsCommunity);
        Assert.Empty(scan.Games.Single().Stores); // their game file is not ours
    }

    [Fact]
    public void ANewerRevisionOfADownloadedGuideTakesItsPlace()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var (id, first) = Theirs();
        var old = vault.AddCommunityGuide(game, first, Origin(id, 1), id);
        var (_, second) = Theirs(body: "Stay left, then right.\n", revision: 2, id: id);

        var now = vault.AddCommunityGuide(game, second, Origin(id, 2), id);

        Assert.Contains(old.Folder, _trashed);
        var only = Assert.Single(vault.Scan().Guides);
        Assert.Equal(2, only.Origin!.PublishedRevision);
        Assert.Equal("Stay left, then right.\n", vault.ReadEntry(only, only.Entries[0]));
        Assert.Single(Directory.GetDirectories(Path.Combine(game.Folder, "community")));
        Assert.Equal(now.Folder, only.Folder);
    }

    [Fact]
    public void ADownloadIsRefusedWhenItIsNotTheGuideAskedForOrIsOneOfOurOwn()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var (id, package) = Theirs();

        Assert.Throws<InvalidDataException>(() => vault.AddCommunityGuide(game, package, Origin(id, 1), Guid.NewGuid()));

        var (_, asMine) = Theirs(id: vault.CreateGuide(game, "My own notes", new PlayedOn()).Id);
        var own = vault.Scan().Guides.Single();
        Assert.Throws<InvalidDataException>(() => vault.AddCommunityGuide(game, asMine, Origin(own.Id, 1), own.Id));

        Assert.False(Directory.Exists(Path.Combine(game.Folder, "community")) &&
                     Directory.GetDirectories(Path.Combine(game.Folder, "community")).Length > 0);
        Assert.DoesNotContain(Directory.GetDirectories(game.Folder), d => Path.GetFileName(d).StartsWith('.'));
    }

    [Fact]
    public void ADownloadedGuideIsNotWrittenTo()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var (id, package) = Theirs();
        var theirs = vault.AddCommunityGuide(game, package, Origin(id, 1), id);

        Assert.Throws<InvalidOperationException>(() => vault.WriteEntry(theirs, theirs.Entries[0], "mine now"));
        Assert.Throws<InvalidOperationException>(() => vault.SaveGuide(theirs));
        Assert.Equal("Stay left.\n", vault.ReadEntry(theirs, theirs.Entries[0]));
    }

    [Fact]
    public void TheStampChangesWhenADownloadedGuideDoes()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var before = vault.Stamp();
        var (id, package) = Theirs();
        vault.AddCommunityGuide(game, package, Origin(id, 1), id);
        Assert.NotEqual(before, vault.Stamp());
    }

    // ---- the site client ----

    [Fact]
    public async Task AGamesGuidesAreListedFromTheSite()
    {
        var (id, package) = Theirs();
        _site.Guides[id] = (3, "Their Elysium notes", package);

        var list = await _services.GuideAccount.Site.GameGuidesAsync(Hades);

        var one = Assert.Single(list.Guides);
        Assert.Equal(id, one.Id);
        Assert.Equal("Their Elysium notes", one.Title);
        Assert.Equal("Someone Else", one.Author);
        Assert.Equal(3, one.Revision);
        Assert.Equal(4.5, one.RatingAverage);
        Assert.Equal(2, one.RatingCount);
        Assert.Equal($"{Address}/g/{id:D}", one.Url);
        Assert.Null(list.Next);
        Assert.Contains("GET /api/v1/games/wd:Q59756366/guides?sort=updated&limit=50", _site.Asked);
    }

    // ---- the page ----

    GuidesViewModel Page()
    {
        var vm = new GuidesViewModel(_services, () => Array.Empty<LibraryItem>(), Trash, a => a(), _ => { });
        vm.SelectedGame = vm.Games.FirstOrDefault();
        return vm;
    }

    [Fact]
    public async Task TheSelectedGamesGuidesOnTheSiteAreOfferedExceptOurOwn()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var own = vault.CreateGuide(game, "My own notes", new PlayedOn());
        var (id, package) = Theirs();
        _site.Guides[id] = (1, "Their Elysium notes", package);
        _site.Guides[own.Id] = (1, "My own notes", package);

        var vm = Page();
        await vm.SiteGuidesLoad;

        var row = Assert.Single(vm.SiteRows);
        Assert.Equal("Their Elysium notes", row.Title);
        Assert.Equal("Get", row.Action);
        Assert.Contains("Someone Else", row.Detail);
        Assert.True(vm.HasSiteRows);

        // Asked once per game per run.
        vm.SelectedGame = vm.Games.First();
        await vm.SiteGuidesLoad;
        Assert.Single(_site.Asked, a => a.Contains("/games/"));
    }

    [Fact]
    public async Task GettingAGuidePutsItInTheVaultAndOpensItForReadingOnly()
    {
        var vault = Mine();
        vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        vault.CreateGuide(vault.Scan().Games.Single(), "My own notes", new PlayedOn());
        var (id, package) = Theirs();
        _site.Guides[id] = (1, "Their Elysium notes", package);
        var vm = Page();
        await vm.SiteGuidesLoad;

        await vm.GetSiteGuideAsync(vm.SiteRows[0]);

        Assert.True(vm.IsReading);
        Assert.Equal(id, vm.Guide!.Id);
        Assert.True(vm.IsCommunityGuide);
        Assert.False(vm.CanEditGuide);
        vm.EditCommand.Execute().Subscribe();
        Assert.False(vm.IsEditing);
        vm.OpenPublishCommand.Execute().Subscribe();
        Assert.False(vm.IsPublishOpen);
        Assert.Equal("Open", vm.SiteRows[0].Action);
        Assert.Contains(vm.GuideRows, r => r.Guide?.Id == id && r.Detail.Contains("Someone Else"));
        Assert.Equal($"{Address}/g/{id:D}", vm.SiteUrl);
    }

    [Fact]
    public async Task ADownloadedGuideThatIsBehindIsOfferedAsAnUpdateAndTakesIt()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var (id, first) = Theirs();
        vault.AddCommunityGuide(game, first, Origin(id, 1), id);
        var (_, second) = Theirs(body: "Stay left, then right.\n", revision: 2, id: id);
        _site.Guides[id] = (2, "Their Elysium notes", second);

        var vm = Page();
        await vm.SiteGuidesLoad;
        Assert.Equal("Update", Assert.Single(vm.SiteRows).Action);

        await vm.GetSiteGuideAsync(vm.SiteRows[0]);

        var now = Vault.Scan().Guides.Single();
        Assert.True(now.IsCommunity);
        Assert.Equal(2, now.Origin!.PublishedRevision);
        Assert.Equal("Open", vm.SiteRows[0].Action);
        Assert.False(vm.HasNewerRevision);
    }

    GuideVault Vault => GuideVault.Open(Path.Combine(_root, "docs", "CogasGuidesVault"), Trash);

    [Fact]
    public async Task RemovingADownloadedGuideSendsItToTheBinAndOffersItAgain()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var (id, package) = Theirs();
        _site.Guides[id] = (1, "Their Elysium notes", package);
        var added = vault.AddCommunityGuide(game, package, Origin(id, 1), id);
        var vm = Page();
        await vm.SiteGuidesLoad;
        vm.Go(new GuideLocation(id));

        vm.RemoveCommunityGuideCommand.Execute().Subscribe();

        Assert.Contains(added.Folder, _trashed);
        Assert.False(vm.IsReading);
        Assert.Empty(Vault.Scan().Guides);
        Assert.Equal("Get", vm.SiteRows[0].Action);
    }

    [Fact]
    public async Task ASiteThatCannotBeReachedLeavesAQuietNoteAndTheLocalGuidesAlone()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        vault.CreateGuide(game, "My own notes", new PlayedOn());
        _site.Down = true;

        var vm = Page();
        await vm.SiteGuidesLoad;

        Assert.Empty(vm.SiteRows);
        Assert.Contains("could not be reached", vm.SiteGuidesMessage);
        Assert.Single(vm.GuideRows);
        Assert.False(vm.HasNotice);
    }

    void SignInAs(string id)
    {
        _services.Settings.SetSecret("guides_site_token|" + Address, "tok123");
        _services.Settings.Set("guides_site_account|" + Address, id + "\nfez\nFez Code");
        _services.GuideAccount = new GuideAccount(_services.Settings, new GuideSite(GuideSite.ParseAddress(Address)!, _site));
    }

    [Fact]
    public async Task MyOwnGuideFetchedOnAnotherPcComesBackAsMineToEdit()
    {
        var vault = Mine();
        vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var (id, package) = Theirs();
        _site.AuthorId = "u_other0000001";
        _site.Guides[id] = (1, "Their Elysium notes", package);
        SignInAs("u_other0000001"); // this account wrote it
        var vm = Page();
        await vm.SiteGuidesLoad;
        Assert.Equal("Get", vm.SiteRows[0].Action);

        await vm.GetSiteGuideAsync(vm.SiteRows[0]);

        var mine = Vault.Scan().Guides.Single();
        Assert.False(mine.IsCommunity);
        Assert.Equal("guides", Path.GetFileName(Path.GetDirectoryName(mine.Folder)));
        Assert.Equal(1, mine.Origin!.PublishedRevision);
        Assert.True(vm.CanEditGuide);
        Assert.Empty(vm.SiteRows); // now listed above, with my own guides
    }

    [Fact]
    public async Task NothingElseStartsWhileAGuideIsDownloading()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var own = vault.CreateGuide(game, "My own notes", new PlayedOn());
        var (id, package) = Theirs();
        _site.Guides[id] = (1, "Their Elysium notes", package);
        var vm = Page();
        await vm.SiteGuidesLoad;
        vm.Go(new GuideLocation(own.Id));
        _site.HoldPackage = new TaskCompletionSource();

        var getting = vm.GetSiteGuideAsync(vm.SiteRows[0]);
        Assert.True(vm.IsGettingSiteGuide);
        vm.EditCommand.Execute().Subscribe();
        Assert.False(vm.IsEditing);
        await vm.PublishAsync();
        Assert.False(vm.IsPublishing);

        _site.HoldPackage.SetResult();
        await getting;
        Assert.Equal(id, vm.Guide!.Id);
    }

    [Fact]
    public async Task AListItemWithOddFieldsIsSkippedAndTheRestShown()
    {
        var vault = Mine();
        vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var (id, package) = Theirs();
        _site.Guides[id] = (1, "Their Elysium notes", package);
        _site.RawItem = $"{{\"id\":\"{Guid.NewGuid():D}\",\"title\":\"Odd\",\"revision\":\"3\",\"rating\":{{\"average\":null,\"count\":null}},\"author\":\"nobody\"}}";

        var vm = Page();
        await vm.SiteGuidesLoad;

        Assert.Equal("Their Elysium notes", Assert.Single(vm.SiteRows).Title);
    }

    [Fact]
    public async Task ADownloadedGuideIsUpdatedFromItsRowNotOfferedTheAuthorsBanner()
    {
        var vault = Mine();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var (id, first) = Theirs();
        vault.AddCommunityGuide(game, first, Origin(id, 1), id);
        var (_, second) = Theirs(revision: 2, id: id);
        _site.Guides[id] = (2, "Their Elysium notes", second);

        var vm = Page();
        await vm.SiteGuidesLoad;
        vm.Go(new GuideLocation(id));
        await vm.SiteCheck;

        Assert.False(vm.HasNewerRevision);
        Assert.Equal("Update", vm.SiteRows[0].Action);
    }

    [Fact]
    public async Task AGameWithoutAWikidataIdIsNotLookedUpOnTheSite()
    {
        var vault = Mine();
        vault.EnsureGame(GameId.NewLocal(), "Homebrew", Array.Empty<StoreListing>());
        var vm = Page();
        await vm.SiteGuidesLoad;
        Assert.Empty(_site.Asked);
        Assert.False(vm.HasSiteRows);
    }
}
