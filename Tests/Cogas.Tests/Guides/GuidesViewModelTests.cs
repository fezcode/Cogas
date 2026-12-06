using System.Reactive.Linq;
using Cogas.Models;
using Cogas.Models.Guides;
using Cogas.Services;
using Cogas.Services.Guides;
using Cogas.ViewModels;
using Cogas.ViewModels.Guides;
using SkiaSharp;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuidesViewModelTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-gvm-" + Guid.NewGuid().ToString("N"));
    readonly AppServices _services;
    readonly List<LibraryItem> _library = new();
    readonly List<string> _trashed = new();

    static readonly GameId Hades = GameId.Parse("wd:Q59756366")!;
    static readonly GameId Celeste = GameId.Parse("wd:Q24693428")!;

    public GuidesViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "data"));
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        _services = new AppServices(Path.Combine(_root, "data"));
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

    GuidesViewModel NewVm() => new(_services, () => _library, Trash, a => a(), _ => { });

    [Fact]
    public void AVaultNamedForThisRunIsOpenedAndTheSavedChoiceIsLeftAlone()
    {
        var other = GuideVault.Create(Path.Combine(_root, "data"), "someone", Trash);
        other.CreateGuide(other.EnsureGame(Celeste, "Celeste", Array.Empty<StoreListing>()), "Strawberries", new PlayedOn());

        var vm = new GuidesViewModel(_services, () => _library, Trash, a => a(), _ => { }, vaultForThisRun: other.Root);

        Assert.True(vm.IsReady);
        Assert.Equal(other.Root, vm.VaultPath);
        Assert.Contains(vm.Games, g => g.Title == "Celeste");
        Assert.Null(_services.Settings.Get("guides_vault"));
    }

    [Fact]
    public void OpeningAGuideTellsTheViewItIsBeingRead()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.Go(new GuideLocation(elysium.Id));

        Assert.True(vm.IsReading);
        Assert.Contains(nameof(GuidesViewModel.IsReading), raised);
    }

    [Fact]
    public void ASaveThatFailsKeepsTheTypedWordsAndTheEditorWhereItIs()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        var file = Path.Combine(elysium.Folder, elysium.Entries[0].File!.Replace('/', Path.DirectorySeparatorChar));

        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None)) // as a sync client holds it
        {
            vm.EntryBody = "Typed while the file was held.";

            vm.SelectEntryCommand.Execute(vm.Outline.First(r => r.Entry.Id == "e2")).Subscribe();
            Assert.Equal("e1", vm.Current!.Entry.Id);
            Assert.Equal("Typed while the file was held.", vm.EntryBody);
            Assert.StartsWith("Could not save", vm.SaveState);

            vm.AddEntryCommand.Execute().Subscribe();
            vm.MoveDownCommand.Execute().Subscribe();
            Assert.Equal("Typed while the file was held.", vm.EntryBody);
            Assert.StartsWith("Could not save", vm.SaveState);

            vm.DoneCommand.Execute().Subscribe();
            Assert.True(vm.IsEditing);
            vm.Go(new GuideLocation(elysium.Id, "e2"));
            Assert.True(vm.IsEditing);
            Assert.Equal("Typed while the file was held.", vm.EntryBody);
        }

        vm.DoneCommand.Execute().Subscribe();
        Assert.False(vm.IsEditing);
        Assert.Equal("Typed while the file was held.", File.ReadAllText(file));
    }

    [Fact]
    public void ComingBackToTheWindowLeavesTheReaderAloneUnlessTheVaultChanged()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id, "e2"));
        vm.RevealCommand.Execute(vm.Sections[0]).Subscribe();
        var section = vm.Sections[0];
        var scrolls = 0;
        vm.ScrollRequested += _ => scrolls++;

        vm.ReloadIfChanged();

        Assert.Same(section, vm.Sections[0]);
        Assert.True(vm.Sections[0].Revealed);
        Assert.Equal(0, scrolls);

        var file = Path.Combine(elysium.Folder, elysium.Entries[1].File!.Replace('/', Path.DirectorySeparatorChar));
        File.WriteAllText(file, "Edited in another program.\n");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(2));

        vm.ReloadIfChanged();

        Assert.Equal("Edited in another program.\n", vm.Sections[0].Markdown);
    }

    sealed class SlowWikidata : IWikidataGames
    {
        public TaskCompletionSource<WikidataMatch> Answer { get; } = new();
        public Task<WikidataMatch> ByStoreIdAsync(string property, string storeId, CancellationToken ct = default) => Answer.Task;
        public Task<WikidataMatch> ByTitleAsync(string title, CancellationToken ct = default) => Answer.Task;
    }

    [Fact]
    public async Task AGuideOpenedForEditingWhileANewOneIsLookedUpIsSavedAndTheNewOneOpens()
    {
        var (elysium, _, _) = Seed();
        var slow = new SlowWikidata();
        _services.GameIds = new GameIdService(_services.Db, slow);
        var item = Item("Outer Wilds", (GameSource.Steam, "753640", true));
        _library.Add(item);
        var vm = NewVm();

        var starting = vm.StartGuideForAsync(item); // waits on the lookup
        vm.Go(new GuideLocation(elysium.Id, "e1"));
        vm.EditCommand.Execute().Subscribe();
        vm.EntryBody = "Written while the lookup was out.";
        slow.Answer.SetResult(new WikidataMatch(LookupOutcome.Found, "Q54497595"));
        await starting;

        Assert.True(vm.IsEditing);
        Assert.Equal("Untitled guide", vm.EditTitle);
        Assert.Equal("Outer Wilds", vm.SelectedGame!.Title);
        Assert.Equal("First entry", vm.EntryTitle);
        var file = Path.Combine(elysium.Folder, elysium.Entries[0].File!.Replace('/', Path.DirectorySeparatorChar));
        Assert.Equal("Written while the lookup was out.", File.ReadAllText(file));
    }

    [Fact]
    public void ReadingTheVaultAgainRefreshesWhatIsShownAboutTheChosenGame()
    {
        Seed();
        var vm = NewVm();
        vm.SelectedGame = vm.Games.First(g => g.Title == "Hades");
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.Reload();

        Assert.Contains(nameof(GuidesViewModel.GameIdText), raised);
        Assert.Contains(nameof(GuidesViewModel.GameStoresText), raised);
        Assert.Contains(nameof(GuidesViewModel.CanFixGame), raised);
    }

    [Fact]
    public void ACustomGameNumberFromSomeoneElsesVaultIsNotTakenForOurOwnCustomGame()
    {
        Seed();
        var theirs = Vault.EnsureGame(GameId.Parse("wd:Q22442597")!, "Hollow Knight",
            new[] { new StoreListing("custom", "7", "Hollow Knight") });
        var ours = Item("My own launcher entry", (GameSource.Custom, "7", true));
        _library.Add(ours);

        var vm = NewVm();

        Assert.Null(vm.ItemFor(theirs));
        Assert.DoesNotContain(vm.Games, g => g.Title == "Hollow Knight" && g.Item == ours);
    }

    GuideVault Vault => GuideVault.Open(Path.Combine(_root, "docs", "CogasGuidesVault"), Trash);

    static LibraryItem Item(string title, params (GameSource Source, string Id, bool Installed)[] entries) => new()
    {
        Title = title,
        Entries = entries.Select(e => new GameEntry
        {
            Source = e.Source, SourceId = e.Id, Title = title, Installed = e.Installed, LaunchUri = e.Installed ? "x" : null,
        }).ToList(),
    };

    /// <summary>A vault with two Hades guides and one Celeste guide, already chosen in settings.</summary>
    (VaultGuide Elysium, VaultGuide Fishing, VaultGuide Chapters) Seed()
    {
        var vault = GuideVault.Create(Path.Combine(_root, "docs"), "fezcode", Trash);
        _services.Settings.Set("guides_vault", vault.Root);

        var hades = vault.EnsureGame(Hades, "Hades", new[] { new StoreListing("steam", "1145360", "Hades") });
        var elysium = vault.CreateGuide(hades, "Getting through Elysium", new PlayedOn("steam", "1145360", "Hades", "1.38290"));
        var corner = new GuideEntry { Id = "e3", Title = "The safe corner" };
        var bosses = new GuideEntry { Id = "e1", Title = "The twin bosses", Tags = { "boss" }, Children = { corner } };
        var build = new GuideEntry { Id = "e2", Title = "Build that worked", Spoiler = true };
        elysium.Entries.AddRange(new[] { bosses, build });
        vault.WriteEntry(elysium, bosses, "Both at once. See [the corner](guide:e3).\n");
        vault.WriteEntry(elysium, corner, "## Positioning\n\nHug the pillar.\n\n## When it fails\n\nRun.\n");
        vault.WriteEntry(elysium, build, "Shield, then [the corner](guide:e3#positioning) and [nowhere](guide:e9).\n");
        vault.SaveGuide(elysium);

        var fishing = vault.CreateGuide(hades, "Fishing spots", new PlayedOn());
        var spots = new GuideEntry { Id = "e1", Title = "River spots" };
        fishing.Entries.Add(spots);
        vault.WriteEntry(fishing, spots, $"After [the corner](guide:{elysium.IdText}/e3) there is a trout pond.\n");
        fishing.Updated = elysium.Updated.AddMinutes(-5);
        vault.SaveGuide(fishing, touch: false);

        var celeste = vault.EnsureGame(Celeste, "Celeste", new[] { new StoreListing("epic", "salt", "Celeste") });
        var chapters = vault.CreateGuide(celeste, "Chapter notes", new PlayedOn());
        var berry = new GuideEntry { Id = "e1", Title = "Strawberries", Tags = { "boss" } };
        chapters.Entries.Add(berry);
        vault.WriteEntry(chapters, berry, "Dash twice.\n");
        chapters.Updated = elysium.Updated.AddDays(-3);
        vault.SaveGuide(chapters, touch: false);
        return (elysium, fishing, chapters);
    }

    // ---- the vault ----

    [Fact]
    public void WithNoVaultTheTabAsksForOne()
    {
        var vm = NewVm();
        Assert.Equal(VaultState.NotSet, vm.State);
        Assert.True(vm.IsFirstRun);
        Assert.Empty(vm.Games);
    }

    [Fact]
    public void CreatingAVaultMakesTheFolderAndRemembersIt()
    {
        var vm = NewVm();
        vm.AuthorName = "fezcode";
        vm.CreateVaultIn(Path.Combine(_root, "docs"));

        Assert.True(vm.IsReady);
        var path = Path.Combine(_root, "docs", "CogasGuidesVault");
        Assert.Equal(path, _services.Settings.Get("guides_vault"));
        Assert.Contains("(name) fezcode", File.ReadAllText(Path.Combine(path, "vault.piml")));
        Assert.True(vm.HasNoGames);
        Assert.True(NewVm().IsReady);
    }

    [Fact]
    public void AVaultThatHasGoneIsReportedAndNothingIsRecreated()
    {
        Seed();
        var path = _services.Settings.Get("guides_vault")!;
        Directory.Delete(path, true);

        var vm = NewVm();
        Assert.Equal(VaultState.Missing, vm.State);
        Assert.True(vm.IsVaultLost);
        Assert.Contains(path, vm.VaultMessage);
        Assert.False(Directory.Exists(path));

        vm.Reload();
        vm.LookAgain();
        Assert.False(Directory.Exists(path));
        Assert.Equal(VaultState.Missing, vm.State);
    }

    [Fact]
    public void AVaultThatDisappearsWhileOpenIsNoticedOnTheNextReload()
    {
        Seed();
        var vm = NewVm();
        Assert.True(vm.IsReady);
        Directory.Delete(_services.Settings.Get("guides_vault")!, true);
        vm.Reload();
        Assert.Equal(VaultState.Missing, vm.State);
        Assert.Empty(vm.Games);
    }

    [Fact]
    public void AFolderThatIsNotAVaultIsRefusedWithAReason()
    {
        var vm = NewVm();
        vm.UseVault(Path.Combine(_root, "docs"));
        Assert.False(vm.IsReady);
        Assert.Contains("vault.piml", vm.VaultMessage);
        Assert.Null(_services.Settings.Get("guides_vault"));
    }

    // ---- games and guides ----

    [Fact]
    public void GamesAreListedMostRecentlyEditedFirstWithTheirCounts()
    {
        Seed();
        var vm = NewVm();
        Assert.Equal(new[] { "Hades", "Celeste" }, vm.Games.Select(g => g.Title));
        Assert.Equal(new[] { "2", "1" }, vm.Games.Select(g => g.CountText));

        vm.GameFilter = "cel";
        Assert.Equal(new[] { "Celeste" }, vm.Games.Select(g => g.Title));
    }

    [Fact]
    public void TheRunningGameIsPinnedFirstEvenWithNoGuides()
    {
        Seed();
        _library.Add(Item("Hollow Knight", (GameSource.Steam, "367520", true)));
        _library.Add(Item("Celeste", (GameSource.Epic, "salt", true)));
        var vm = NewVm();
        Assert.Equal(2, vm.Games.Count);

        _services.Running.OnSessionStarted("Hollow Knight", "Steam:367520");
        Assert.Equal("Hollow Knight", vm.Games[0].Title);
        Assert.Equal("Now playing", vm.Games[0].Note);
        Assert.Null(vm.Games[0].Game);

        _services.Running.OnSessionEnded("Hollow Knight");
        _services.Running.OnSessionStarted("Celeste", "Epic:salt");
        Assert.Equal(new[] { "Celeste", "Hades" }, vm.Games.Select(g => g.Title));
        Assert.True(vm.Games[0].IsRunning);
        Assert.NotNull(vm.Games[0].Game);
    }

    [Fact]
    public void SelectingAGameListsItsGuidesNewestFirstAndDamagedOnesToo()
    {
        var (elysium, _, _) = Seed();
        var broken = Path.Combine(Path.GetDirectoryName(elysium.Folder)!, "broken-guide");
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "guide.piml"), "(format) 1\n(title\n");

        var vm = NewVm();
        vm.SelectedGame = vm.Games[0];
        Assert.Equal(new[] { "Getting through Elysium", "Fishing spots", "broken-guide" }, vm.GuideRows.Select(r => r.Title));
        Assert.True(vm.GuideRows[2].IsDamaged);
        Assert.Contains("guide.piml, line 2", vm.GuideRows[2].Detail);
        Assert.Contains("3 entries", vm.GuideRows[0].Detail);
        Assert.Equal("wd:Q59756366", vm.GameIdText);
        Assert.Equal("Steam", vm.GameStoresText);
    }

    [Fact]
    public async Task ANewGuideForALibraryGameMakesItsFolderAndOpensForWriting()
    {
        Seed();
        var item = Item("Hollow Knight", (GameSource.Steam, "367520", false), (GameSource.Gog, "1308320804", true));
        _library.Add(item);
        _services.GameIds.Remember(item, GameId.Parse("wd:Q22442597")!);
        _services.PlayHistory.Record("Hollow Knight", "Steam:367520");

        var vm = NewVm();
        await vm.StartGuideForAsync(item);

        Assert.True(vm.IsEditing);
        Assert.Equal("Hollow Knight", vm.SelectedGame!.Title);
        Assert.Equal("Untitled guide", vm.EditTitle);
        Assert.Equal("First entry", vm.EntryTitle);
        Assert.Equal(2, vm.Listings.Count);
        Assert.Equal("steam", vm.SelectedListing!.Listing.Store);

        var game = Vault.Scan().Games.Single(g => g.Title == "Hollow Knight");
        Assert.Equal("wd:Q22442597", game.Id.Value);
        Assert.Equal(new[] { "steam:367520", "gog:1308320804" }, game.Stores.Select(s => s.Key));
        var guide = Assert.Single(game.Guides);
        Assert.Equal(new PlayedOn("steam", "367520", "Hollow Knight"), guide.PlayedOn);
        Assert.Equal("fezcode", guide.Author.Name);
        Assert.Equal(1, guide.Revision);
    }

    // ---- reading ----

    [Fact]
    public void OpeningAGuideShowsItsFirstEntryAndTheOutline()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id));

        Assert.True(vm.HasGuide);
        Assert.Equal("Hades", vm.SelectedGame!.Title);
        Assert.Equal(new[] { "1", "1.1", "2" }, vm.Outline.Select(r => r.Number));
        Assert.Equal("e1", vm.Current!.Entry.Id);
        Assert.True(vm.Current.IsCurrent);

        var section = Assert.Single(vm.Sections);
        Assert.Equal("The twin bosses", section.Title);
        Assert.Contains("Both at once", section.Markdown);
        Assert.Equal(elysium.Folder, section.Folder);
        Assert.Equal(new[] { "boss" }, section.Tags);
        Assert.False(vm.HasPrevious);
        Assert.Equal("1.1  The safe corner", vm.NextTitle);

        Assert.Equal("Getting through Elysium", vm.GuideTitle);
        Assert.Equal("Steam, Hades, version 1.38290", vm.PlayedOnText);
        Assert.Equal("Revision 1", vm.RevisionText);
        Assert.Equal("By fezcode", vm.AuthorText);
    }

    [Fact]
    public void AnEntryShowsItsHeadingsAndWhoRefersToIt()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id, "e3"));

        Assert.Equal(new[] { "Positioning", "When it fails" }, vm.OnThisPage.Select(p => p.Label));
        Assert.Equal("when-it-fails", vm.OnThisPage[1].Location.Anchor);
        Assert.Equal(new[] { "The twin bosses", "Build that worked", "River spots" }, vm.ReferredBy.Select(p => p.Label));
        Assert.Equal(new[] { null, null, "Fishing spots" }, vm.ReferredBy.Select(p => p.Detail));
        Assert.True(vm.ShowAside);
    }

    [Fact]
    public void InternalLinksNavigateAndBackAndForwardRetraceThem()
    {
        var (elysium, fishing, _) = Seed();
        var vm = NewVm();
        string? scrolled = "unset";
        vm.ScrollRequested += a => scrolled = a;

        vm.Go(new GuideLocation(fishing.Id));
        Assert.False(vm.CanGoBack);
        vm.OpenLinkCommand.Execute($"guide:{elysium.IdText}/e3").Subscribe();
        Assert.Equal("Getting through Elysium", vm.GuideTitle);
        Assert.Equal("e3", vm.Current!.Entry.Id);

        vm.OpenLinkCommand.Execute("guide:e2").Subscribe();
        vm.OpenLinkCommand.Execute("guide:e3#positioning").Subscribe();
        Assert.Equal("positioning", scrolled);
        vm.OpenLinkCommand.Execute("guide:e9").Subscribe();
        Assert.Equal("e3", vm.Current.Entry.Id);

        vm.BackCommand.Execute().Subscribe();
        Assert.Equal("e2", vm.Current!.Entry.Id);
        vm.BackCommand.Execute().Subscribe();
        vm.BackCommand.Execute().Subscribe();
        Assert.Equal("Fishing spots", vm.GuideTitle);
        Assert.False(vm.CanGoBack);
        Assert.True(vm.CanGoForward);
        vm.ForwardCommand.Execute().Subscribe();
        Assert.Equal("Getting through Elysium", vm.GuideTitle);

        Assert.True(vm.LinkCheck("guide:e3"));
        Assert.False(vm.LinkCheck("guide:e9"));
    }

    [Fact]
    public void PreviousAndNextWalkTheReadingOrder()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id));
        vm.NextCommand.Execute().Subscribe();
        vm.NextCommand.Execute().Subscribe();
        Assert.Equal("e2", vm.Current!.Entry.Id);
        Assert.False(vm.HasNext);
        vm.NextCommand.Execute().Subscribe();
        vm.PreviousCommand.Execute().Subscribe();
        Assert.Equal("e3", vm.Current.Entry.Id);
    }

    [Fact]
    public void TheWholeGuideCanBeReadOnOnePage()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id));
        vm.WholeGuide = true;
        Assert.Equal(new[] { "1", "1.1", "2" }, vm.Sections.Select(s => s.Number));
        Assert.Equal(new[] { 1, 2, 1 }, vm.Sections.Select(s => s.Depth));
        Assert.False(vm.HasNext);
        vm.WholeGuide = false;
        Assert.Single(vm.Sections);
    }

    [Fact]
    public void ASpoilerStaysShutUntilAsked()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id, "e2"));
        var section = vm.Sections[0];
        Assert.True(section.ShowSpoilerGate);
        Assert.False(section.ShowBody);
        vm.RevealCommand.Execute(section).Subscribe();
        Assert.True(section.ShowBody);
        Assert.False(section.ShowSpoilerGate);
    }

    [Fact]
    public void CollapsingAnEntryHidesWhatIsUnderIt()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id));
        vm.ToggleExpandCommand.Execute(vm.Outline[0]).Subscribe();
        Assert.Equal(new[] { true, false, true }, vm.Outline.Select(r => r.IsShown));
        vm.Go(new GuideLocation(elysium.Id, "e3"));
        Assert.All(vm.Outline, r => Assert.True(r.IsShown));
    }

    [Fact]
    public void TheIndexFollowsItsScope()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id));
        Assert.Empty(vm.Index);
        vm.ShowIndex = true;
        Assert.Equal(new[] { "B", "G", "T" }, vm.Index.Select(g => g.Letter));
        Assert.Equal(new[] { "boss", "Build that worked" }, vm.Index[0].Terms.Select(t => t.Term));

        vm.SetScopeCommand.Execute("Game").Subscribe();
        Assert.Contains(vm.Index, g => g.Terms.Any(t => t.Term == "River spots"));
        vm.SetScopeCommand.Execute("Vault").Subscribe();
        var boss = vm.Index.SelectMany(g => g.Terms).Single(t => t.Term == "boss");
        Assert.Equal(new[] { "The twin bosses", "Strawberries" }, boss.Places.Select(p => p.Label));
        Assert.Equal(new[] { null, "Chapter notes" }, boss.Places.Select(p => p.Detail));
    }

    [Fact]
    public void SearchListsHitsAndOpeningOneGoesThere()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id));
        vm.Query = "trout";
        Assert.True(vm.HasNoHits);
        vm.Scope = GuideScope.Game;
        var hit = Assert.Single(vm.Hits);
        Assert.Equal("River spots", hit.Title);
        Assert.Equal("Fishing spots", hit.Where);

        vm.OpenHitCommand.Execute(hit).Subscribe();
        Assert.Equal("Fishing spots", vm.GuideTitle);
        Assert.False(vm.IsSearching);
    }

    [Fact]
    public void SearchWorksBeforeAnyGuideIsOpen()
    {
        Seed();
        var vm = NewVm();
        vm.Query = "dash";
        Assert.Equal("Strawberries", Assert.Single(vm.Hits).Title);
    }

    [Fact]
    public void ReloadPicksUpOutsideEditsAndKeepsThePlace()
    {
        var (elysium, _, _) = Seed();
        var vm = NewVm();
        vm.Go(new GuideLocation(elysium.Id, "e3"));
        File.WriteAllText(Path.Combine(elysium.Folder, "entries", "02-the-safe-corner.md"), "Changed outside.\n");

        vm.Reload();
        Assert.Equal("e3", vm.Current!.Entry.Id);
        Assert.Contains("Changed outside", vm.Sections[0].Markdown);
        Assert.Empty(vm.OnThisPage);

        Directory.Delete(elysium.Folder, true);
        vm.Reload();
        Assert.False(vm.HasGuide);
        Assert.Equal(new[] { "Fishing spots" }, vm.GuideRows.Select(r => r.Title));
    }

    // ---- editing ----

    GuidesViewModel Editing(VaultGuide guide, string entry = "e1")
    {
        var vm = NewVm();
        vm.Go(new GuideLocation(guide.Id, entry));
        vm.EditCommand.Execute().Subscribe();
        Assert.True(vm.IsEditing);
        return vm;
    }

    VaultGuide OnDisk(VaultGuide guide) => Vault.Scan().Guides.Single(g => g.Id == guide.Id);

    [Fact]
    public void TypingIsWrittenToTheEntryFileOnSave()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        Assert.Contains("Both at once", vm.EntryBody);

        vm.EntryBody = "Rewritten.\n";
        Assert.Equal("Unsaved changes", vm.SaveState);
        vm.SaveNow();
        Assert.Equal("Saved", vm.SaveState);
        Assert.Equal("Rewritten.\n", File.ReadAllText(Path.Combine(elysium.Folder, "entries", "01-the-twin-bosses.md")));
    }

    [Fact]
    public void SwitchingEntryMidEditSavesTheOneBeingLeft()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        vm.EntryBody = "First changed.\n";
        vm.SelectEntryCommand.Execute(vm.Outline[2]).Subscribe();

        Assert.True(vm.IsEditing);
        Assert.Equal("Build that worked", vm.EntryTitle);
        Assert.True(vm.EntrySpoiler);
        vm.EntryBody = "Second changed.\n";
        vm.DoneCommand.Execute().Subscribe();

        Assert.False(vm.IsEditing);
        var disk = OnDisk(elysium);
        Assert.Equal("First changed.\n", Vault.ReadEntry(disk, disk.Find("e1")!));
        Assert.Equal("Second changed.\n", Vault.ReadEntry(disk, disk.Find("e2")!));
        Assert.Equal("e2", vm.Current!.Entry.Id);
        Assert.Contains("Second changed", vm.Sections[0].Markdown);
    }

    [Fact]
    public void LeavingForAnotherGuideSavesFirstAndWritesNothingToTheOther()
    {
        var (elysium, fishing, _) = Seed();
        var before = File.ReadAllText(Path.Combine(fishing.Folder, "guide.piml"));
        var vm = Editing(elysium);
        vm.EntryBody = "Kept.\n";
        vm.Go(new GuideLocation(fishing.Id));

        Assert.False(vm.IsEditing);
        Assert.Equal("Kept.\n", Vault.ReadEntry(OnDisk(elysium), OnDisk(elysium).Find("e1")!));
        Assert.Equal(before, File.ReadAllText(Path.Combine(fishing.Folder, "guide.piml")));
        vm.SaveNow();
        Assert.Equal(before, File.ReadAllText(Path.Combine(fishing.Folder, "guide.piml")));
    }

    [Fact]
    public void HeaderFieldsAreSavedAndTheFolderFollowsTheTitle()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        vm.EditTitle = "Elysium, finally";
        vm.EditSummary = "Short.";
        vm.EditGameVersion = "1.40";
        vm.EditEdition = "Hades GOTY";
        vm.EntryTitle = "Theseus and Asterius";
        vm.EntrySpoiler = true;
        vm.NewTag = "arena";
        vm.AddTagCommand.Execute().Subscribe();
        vm.RemoveTagCommand.Execute("boss").Subscribe();
        Assert.Equal("Theseus and Asterius", vm.Outline[0].Title);
        vm.DoneCommand.Execute().Subscribe();

        var disk = OnDisk(elysium);
        Assert.Equal("Elysium, finally", disk.Title);
        Assert.Equal("Short.", disk.Summary);
        Assert.Equal(new PlayedOn("steam", "1145360", "Hades GOTY", "1.40"), disk.PlayedOn);
        Assert.StartsWith("elysium-finally-", Path.GetFileName(disk.Folder));
        var entry = disk.Find("e1")!;
        Assert.Equal("Theseus and Asterius", entry.Title);
        Assert.True(entry.Spoiler);
        Assert.Equal(new[] { "arena" }, entry.Tags);
        Assert.Equal("Elysium, finally", vm.GuideTitle);
        Assert.Contains(vm.GuideRows, r => r.Title == "Elysium, finally");
    }

    [Fact]
    public void ATitleLeftEmptyGetsAPlainName()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        vm.EditTitle = "  ";
        vm.EntryTitle = "";
        vm.DoneCommand.Execute().Subscribe();
        var disk = OnDisk(elysium);
        Assert.Equal("Untitled guide", disk.Title);
        Assert.Equal("Untitled", disk.Find("e1")!.Title);
    }

    [Fact]
    public void EntriesCanBeAddedNestedMovedAndLifted()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium, "e2");

        vm.AddEntryCommand.Execute().Subscribe();
        Assert.Equal("New entry", vm.EntryTitle);
        var added = vm.Current!.Entry.Id;
        Assert.Equal(new[] { "e1", "e3", "e2", added }, vm.Outline.Select(r => r.Entry.Id));

        vm.EntryBody = "Fresh text.\n";
        vm.IndentCommand.Execute().Subscribe();
        Assert.Equal("2.1", vm.Current!.Number);
        Assert.Equal("Fresh text.\n", vm.EntryBody);

        vm.OutdentCommand.Execute().Subscribe();
        Assert.Equal("3", vm.Current!.Number);
        vm.MoveUpCommand.Execute().Subscribe();
        vm.MoveUpCommand.Execute().Subscribe();
        vm.MoveUpCommand.Execute().Subscribe();
        Assert.Equal("1", vm.Current!.Number);
        vm.MoveDownCommand.Execute().Subscribe();
        Assert.Equal("2", vm.Current!.Number);

        vm.AddChildCommand.Execute().Subscribe();
        Assert.Equal("2.1", vm.Current!.Number);
        vm.DoneCommand.Execute().Subscribe();

        var disk = OnDisk(elysium);
        Assert.Equal(new[] { "e1", added, "e2" }, disk.Entries.Select(e => e.Id));
        Assert.Equal("Fresh text.\n", Vault.ReadEntry(disk, disk.Find(added)!));
        Assert.Single(disk.Find(added)!.Children);
        Assert.Null(disk.Find(added)!.Children[0].File);
    }

    [Fact]
    public void NestingStopsAtTheProfilesDepth()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium, "e3");
        vm.AddChildCommand.Execute().Subscribe();
        vm.AddChildCommand.Execute().Subscribe();
        Assert.Equal(4, vm.Current!.Depth);
        vm.AddChildCommand.Execute().Subscribe();
        Assert.Equal(4, vm.Current!.Depth);
        Assert.Contains("4 deep", vm.EditorMessage);

        vm.SelectEntryCommand.Execute(vm.Outline.Single(r => r.Entry.Id == "e2")).Subscribe();
        vm.MoveUpCommand.Execute().Subscribe();
        Assert.Equal("1", vm.Current!.Number);
        vm.SelectEntryCommand.Execute(vm.Outline.Single(r => r.Entry.Id == "e1")).Subscribe();
        vm.IndentCommand.Execute().Subscribe();
        Assert.Equal("2", vm.Current!.Number);
        Assert.Contains("4 deep", vm.EditorMessage);
    }

    [Fact]
    public void DeletingAnEntryAsksFirstAndBinsItsFiles()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        vm.AskDeleteEntryCommand.Execute().Subscribe();
        Assert.True(vm.ConfirmingDeleteEntry);
        Assert.Empty(_trashed);
        vm.CancelDeleteCommand.Execute().Subscribe();
        Assert.False(vm.ConfirmingDeleteEntry);

        vm.AskDeleteEntryCommand.Execute().Subscribe();
        vm.ConfirmDeleteEntryCommand.Execute().Subscribe();
        Assert.Equal(2, _trashed.Count);
        Assert.Equal(new[] { "e2" }, vm.Outline.Select(r => r.Entry.Id));
        Assert.Equal("Build that worked", vm.EntryTitle);
        Assert.Equal(new[] { "e2" }, OnDisk(elysium).AllEntries.Select(e => e.Id));
    }

    [Fact]
    public void DeletingAGuideAsksFirstAndReturnsToTheList()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        vm.AskDeleteGuideCommand.Execute().Subscribe();
        vm.ConfirmDeleteGuideCommand.Execute().Subscribe();
        Assert.Equal(new[] { elysium.Folder }, _trashed);
        Assert.False(vm.HasGuide);
        Assert.False(vm.IsEditing);
        Assert.Equal(new[] { "Fishing spots" }, vm.GuideRows.Select(r => r.Title));
    }

    static byte[] Png(int w, int h)
    {
        using var bmp = new SKBitmap(w, h);
        using (var canvas = new SKCanvas(bmp)) canvas.Clear(SKColors.Teal);
        using var image = SKImage.FromBitmap(bmp);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    [Fact]
    public async Task APastedPictureIsStoredAndStaysListedAsUnusedUntilReferenced()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        var markdown = await vm.AddImageAsync(Png(1920, 1080), "clipboard");

        Assert.Matches(@"^!\[\]\(media/[0-9a-f]{12}\.webp\)$", markdown);
        var media = Assert.Single(OnDisk(elysium).Media);
        Assert.Equal((1280, 720), (media.Width, media.Height));
        Assert.Equal("clipboard", media.Source);
        Assert.True(File.Exists(Path.Combine(elysium.Folder, media.File.Replace('/', Path.DirectorySeparatorChar))));

        vm.SaveNow();
        vm.EntryTitle = "x";
        vm.SaveNow();
        Assert.Single(vm.UnusedMedia);

        vm.EntryBody += "\n" + markdown + "\n";
        vm.SaveNow();
        Assert.Empty(vm.UnusedMedia);

        vm.EntryBody = "No picture now.\n";
        vm.SaveNow();
        var unused = Assert.Single(vm.UnusedMedia);
        Assert.Single(OnDisk(elysium).Media);
        vm.RemoveMediaCommand.Execute(unused).Subscribe();
        Assert.Empty(OnDisk(elysium).Media);
        Assert.Contains(_trashed, p => p.EndsWith(".webp"));
    }

    [Fact]
    public async Task APictureThatCannotBeReadIsRefusedWithAMessage()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        Assert.Null(await vm.AddImageAsync(new byte[] { 1, 2, 3 }, "file"));
        Assert.Contains("not a picture", vm.EditorMessage);
        Assert.Empty(OnDisk(elysium).Media);
    }

    [Fact]
    public void ThePictureFormatChoiceIsKeptInSettings()
    {
        Seed();
        var vm = NewVm();
        Assert.True(vm.SaveAsWebp);

        vm.SaveAsJpeg = true;

        Assert.False(vm.SaveAsWebp);
        Assert.Equal("jpeg", _services.Settings.Get(GuidesViewModel.ImageFormatSetting));
        vm.SaveAsWebp = true;
        Assert.Equal("webp", _services.Settings.Get(GuidesViewModel.ImageFormatSetting));
        Assert.False(NewVm().SaveAsJpeg);
    }

    [Fact]
    public async Task JpegIsUsedWhenSettingsSaySo()
    {
        var (elysium, _, _) = Seed();
        _services.Settings.Set(GuidesViewModel.ImageFormatSetting, "jpeg");
        var vm = Editing(elysium);
        Assert.EndsWith(".jpg)", await vm.AddImageAsync(Png(300, 200), "file"));
    }

    [Fact]
    public void TheEditorListsBrokenLinksAndOffersLinkTargets()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        var broken = Assert.Single(vm.BrokenLinks);
        Assert.Equal(("nowhere", "guide:e9", "Build that worked"), (broken.Text, broken.Target, broken.EntryTitle));

        var choices = vm.LinkChoices();
        Assert.Equal("1  The twin bosses", choices[0].Label);
        Assert.Equal("guide:e1", choices[0].Target);
        Assert.Contains(choices, c => c.Label == "Positioning" && c.Target == "guide:e3#positioning");
        Assert.Contains(choices, c => c.Label == "Fishing spots" && c.Target.EndsWith("/"));
        Assert.Contains(choices, c => c.Label == "1  Strawberries" && c.Target.EndsWith("/e1"));
    }

    [Fact]
    public void ReloadDoesNotDisturbAnEditInProgress()
    {
        var (elysium, _, _) = Seed();
        var vm = Editing(elysium);
        vm.EntryBody = "Unsaved words.\n";
        vm.Reload();
        Assert.True(vm.IsEditing);
        Assert.Equal("Unsaved words.\n", vm.EntryBody);
    }

    // ---- wrong game? ----

    [Fact]
    public void AWrongMatchCanBeCorrectedByPastingAnId()
    {
        Seed();
        var vm = NewVm();
        vm.SelectedGame = vm.Games.Single(g => g.Title == "Celeste");
        vm.GameIdInput = "not an id";
        vm.ApplyGameIdCommand.Execute().Subscribe();
        Assert.True(vm.HasNotice);
        Assert.Equal("wd:Q24693428", vm.GameIdText);

        vm.GameIdInput = "https://www.wikidata.org/wiki/Q777";
        vm.ApplyGameIdCommand.Execute().Subscribe();
        Assert.Equal("wd:Q777", vm.GameIdText);
        Assert.False(vm.HasNotice);
        Assert.Equal("celeste-Q777", Path.GetFileName(Vault.Scan().Games.Single(g => g.Title == "Celeste").Folder));

        vm.ClearGameIdCommand.Execute().Subscribe();
        Assert.True(vm.GameIsLocal);
    }

    [Fact]
    public void CorrectingToAGameThatExistsMergesTheTwo()
    {
        Seed();
        var vm = NewVm();
        vm.SelectedGame = vm.Games.Single(g => g.Title == "Celeste");
        vm.GameIdInput = "Q59756366";
        vm.ApplyGameIdCommand.Execute().Subscribe();
        var game = Assert.Single(vm.Games);
        Assert.Equal("Hades", game.Title);
        Assert.Equal("3", game.CountText);
    }
}
