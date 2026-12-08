using System.Collections.ObjectModel;
using System.Reactive;
using Avalonia;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Models.Guides;
using Cogas.Services;
using Cogas.Services.Guides;
using Cogas.ViewModels.Guides;
using ReactiveUI;

namespace Cogas.ViewModels;

public enum VaultState
{
    /// <summary>No vault has been chosen yet: show the setup panel.</summary>
    NotSet,
    /// <summary>A vault was chosen but its folder is not there now.</summary>
    Missing,
    /// <summary>The folder is there but cannot be used as it stands.</summary>
    Problem,
    Ready,
}

/// <summary>
/// The Guides tab: the user's own guides, per game, read like a small encyclopedia
/// and edited in place. Everything shown is read from the vault folder; this class
/// keeps nothing the files do not.
/// </summary>
public sealed partial class GuidesViewModel : ViewModelBase
{
    const string VaultSetting = "guides_vault";
    public const string ImageFormatSetting = "guides_image_format";

    readonly AppServices _services;
    readonly Func<IReadOnlyList<LibraryItem>> _libraryItems;
    readonly Action<string>? _recycle;
    readonly Action<Action> _post;
    readonly Action<Action>? _scheduleSave;
    readonly GuideProfile _profile = GuideProfile.V1;

    GuideVault? _vault;
    VaultSnapshot _snapshot = new();
    GuideLibrary _library = GuideLibrary.Empty;
    ILookup<(Guid, string), LinkSource>? _backlinks;
    List<OutlineNode> _outlineNodes = new();

    readonly List<GuideLocation> _history = new();
    int _historyAt = -1;

    /// <param name="libraryItems">The games Cogas knows, for Now playing and for starting a guide from the library.</param>
    /// <param name="recycle">Where deleted files go; the Recycle Bin unless a test says otherwise.</param>
    /// <param name="post">Runs something on the UI thread.</param>
    /// <param name="scheduleSave">Arranges for <see cref="SaveNow"/> to run a moment after typing stops.</param>
    public GuidesViewModel(AppServices services, Func<IReadOnlyList<LibraryItem>>? libraryItems = null,
        Action<string>? recycle = null, Action<Action>? post = null, Action<Action>? scheduleSave = null,
        string? vaultForThisRun = null)
    {
        _services = services;
        _libraryItems = libraryItems ?? (() => Array.Empty<LibraryItem>());
        _recycle = recycle;
        _post = post ?? (a => Dispatcher.UIThread.Post(a));
        _scheduleSave = scheduleSave;
        _vaultForThisRun = string.IsNullOrWhiteSpace(vaultForThisRun) ? null : vaultForThisRun;

        _authorName = services.Settings.Get("guides_author") ?? "";

        NewGuideCommand = ReactiveCommand.CreateFromTask(NewGuideAsync);
        OpenGuideCommand = ReactiveCommand.Create<GuideRow>(row =>
        {
            if (row.Guide != null) Go(new GuideLocation(row.Guide.Id));
        });
        CloseGuideCommand = ReactiveCommand.Create(CloseGuide);
        SelectEntryCommand = ReactiveCommand.Create<OutlineRow>(SelectEntry);
        ToggleExpandCommand = ReactiveCommand.Create<OutlineRow>(ToggleExpand);
        GoToCommand = ReactiveCommand.Create<GuideLocation>(loc => Go(loc));
        OpenLinkCommand = ReactiveCommand.Create<string>(OpenLink);
        OpenImageCommand = ReactiveCommand.Create<string>(path => { LightboxPath = path; });
        CloseLightboxCommand = ReactiveCommand.Create(() => { LightboxPath = null; });
        BackCommand = ReactiveCommand.Create(() => Step(-1));
        ForwardCommand = ReactiveCommand.Create(() => Step(1));
        PreviousCommand = ReactiveCommand.Create(() => StepEntry(-1));
        NextCommand = ReactiveCommand.Create(() => StepEntry(1));
        RevealCommand = ReactiveCommand.Create<SectionRow>(s => s.Reveal());
        ShowOutlineCommand = ReactiveCommand.Create(() => { ShowIndex = false; });
        ShowIndexCommand = ReactiveCommand.Create(() => { ShowIndex = true; });
        SetScopeCommand = ReactiveCommand.Create<string>(s => Scope = Enum.Parse<GuideScope>(s));
        OpenHitCommand = ReactiveCommand.Create<HitRow>(hit =>
        {
            Query = "";
            Go(hit.Location);
        });
        ApplyGameIdCommand = ReactiveCommand.Create(ApplyGameId);
        ClearGameIdCommand = ReactiveCommand.Create(ClearGameId);
        OpenVaultFolderCommand = ReactiveCommand.Create(() =>
        {
            if (_vault != null && Directory.Exists(_vault.Root)) Launcher.OpenFolder(_vault.Root);
        });

        InitEditor();
        InitPublish();
        InitCommunity();

        services.Running.Changed += () => _post(RefreshGames);
        LoadVault();
    }

    // =====================================================================
    // The vault
    // =====================================================================

    VaultState _state = VaultState.NotSet;
    public VaultState State
    {
        get => _state;
        private set
        {
            this.RaiseAndSetIfChanged(ref _state, value);
            this.RaisePropertyChanged(nameof(IsReady));
            this.RaisePropertyChanged(nameof(NeedsSetup));
            this.RaisePropertyChanged(nameof(IsFirstRun));
            this.RaisePropertyChanged(nameof(IsVaultLost));
            this.RaisePropertyChanged(nameof(HasVault));
            this.RaisePropertyChanged(nameof(VaultPath));
        }
    }

    public bool IsReady => State == VaultState.Ready;
    public bool NeedsSetup => State != VaultState.Ready;
    public bool IsFirstRun => State == VaultState.NotSet;
    public bool IsVaultLost => State is VaultState.Missing or VaultState.Problem;

    string _vaultMessage = "";
    /// <summary>What is wrong with the configured vault, in words for the user.</summary>
    public string VaultMessage { get => _vaultMessage; private set => this.RaiseAndSetIfChanged(ref _vaultMessage, value); }

    public string VaultPath => _vault?.Root ?? _services.Settings.Get(VaultSetting) ?? "";

    string _authorName;
    /// <summary>The name written into new guides. Asked for at setup; kept in the vault afterwards.</summary>
    public string AuthorName { get => _authorName; set => this.RaiseAndSetIfChanged(ref _authorName, value); }

    string? _notice;
    /// <summary>One line about the last thing that did not go as asked.</summary>
    public string? Notice
    {
        get => _notice;
        set
        {
            this.RaiseAndSetIfChanged(ref _notice, value);
            this.RaisePropertyChanged(nameof(HasNotice));
        }
    }

    public bool HasNotice => !string.IsNullOrEmpty(Notice);

    /// <summary>A vault named on the command line: used for this run, never written to settings.</summary>
    readonly string? _vaultForThisRun;

    void LoadVault()
    {
        var path = _vaultForThisRun ?? _services.Settings.Get(VaultSetting);
        if (string.IsNullOrWhiteSpace(path))
        {
            _vault = null;
            State = VaultState.NotSet;
            return;
        }
        Open(path);
    }

    void Open(string path)
    {
        try
        {
            _vault = GuideVault.Open(path, _recycle);
            if (!string.IsNullOrWhiteSpace(_vault.Author.Name)) AuthorName = _vault.Author.Name;
            VaultMessage = "";
            State = VaultState.Ready;
            this.RaisePropertyChanged(nameof(VaultPath));
            Reload();
        }
        catch (VaultException ex)
        {
            _vault = null;
            VaultMessage = ex.Problem == VaultProblem.Missing
                ? $"The vault at {path} cannot be found. If it is on a drive that is unplugged, connect it and choose Look again."
                : ex.Message;
            State = ex.Problem == VaultProblem.Missing ? VaultState.Missing : VaultState.Problem;
            ClearEverything();
        }
    }

    /// <summary>Makes <c>CogasGuidesVault</c> inside the chosen folder and starts using it.</summary>
    public void CreateVaultIn(string parentFolder)
    {
        try
        {
            var vault = GuideVault.Create(parentFolder, AuthorName.Trim(), _recycle);
            if (string.IsNullOrWhiteSpace(vault.Author.Name) && !string.IsNullOrWhiteSpace(AuthorName))
                vault.SetAuthorName(AuthorName);
            _services.Settings.Set(VaultSetting, vault.Root);
            _services.Settings.Set("guides_author", AuthorName.Trim());
            Open(vault.Root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or VaultException)
        {
            VaultMessage = "The vault could not be made there: " + ex.Message;
            State = VaultState.Problem;
        }
    }

    /// <summary>Starts using a folder that already holds a vault.</summary>
    public void UseVault(string folder)
    {
        try
        {
            var vault = GuideVault.Open(folder, _recycle);
            _services.Settings.Set(VaultSetting, vault.Root);
            Open(vault.Root);
        }
        catch (VaultException ex)
        {
            VaultMessage = ex.Message;
            if (State == VaultState.Ready) Notice = ex.Message;
            else State = _services.Settings.Get(VaultSetting) == null ? VaultState.NotSet : State;
            this.RaisePropertyChanged(nameof(HasVaultMessage));
        }
    }

    /// <summary>How pasted and picked pictures are stored from now on. Pictures already in a guide are left as they are.</summary>
    public bool SaveAsJpeg
    {
        get => _services.Settings.Get(ImageFormatSetting) == "jpeg";
        set
        {
            _services.Settings.Set(ImageFormatSetting, value ? "jpeg" : "webp");
            this.RaisePropertyChanged();
            this.RaisePropertyChanged(nameof(SaveAsWebp));
        }
    }

    public bool SaveAsWebp
    {
        get => !SaveAsJpeg;
        set { if (value) SaveAsJpeg = false; }
    }

    public bool HasVault => _vault != null;

    public bool HasVaultMessage => !string.IsNullOrEmpty(VaultMessage);

    /// <summary>Looks for the configured vault again, e.g. after a drive is plugged back in.</summary>
    public void LookAgain() => LoadVault();

    string? _stamp;

    /// <summary>
    /// What the window does on coming back to the front: read the vault again only if
    /// something in it changed meanwhile. Otherwise the reader keeps its place, its
    /// scroll position and the spoilers already shown.
    /// </summary>
    public void ReloadIfChanged()
    {
        if (IsEditing || IsPublishing) return;
        if (_vault is { Exists: true } vault && _stamp != null && vault.Stamp() == _stamp) return;
        Reload();
    }

    /// <summary>
    /// Reads the vault from disk again, keeping the reader where it was. Called when the
    /// tab is shown and when the window comes back to the front, so edits made outside
    /// Cogas appear. Skipped while editing: the editor's text is newer than the disk.
    /// </summary>
    public void Reload()
    {
        // Not while editing (the editor's text is newer than the disk) and not while a guide is
        // being sent: the guide on screen is the one whose file is about to record the publish.
        if (IsEditing || (IsPublishing && !_replacing)) return;
        if (_vault == null)
        {
            if (State != VaultState.NotSet) LoadVault();
            return;
        }
        if (!_vault.Exists)
        {
            Open(_vault.Root); // reports it as missing rather than recreating anything
            return;
        }

        var gameKey = SelectedGame?.Key;
        var here = Guide != null ? new GuideLocation(Guide.Id, CurrentEntryId) : null;

        _stamp = _vault.Stamp();
        _snapshot = _vault.Scan();
        _library = new GuideLibrary(_snapshot.Guides, _vault.ReadEntry);
        _backlinks = null;

        RefreshGames();
        SelectedGame = Games.FirstOrDefault(g => g.Key == gameKey) ?? SelectedGame;

        if (here != null && _library.Guide(here.Guide) != null) Show(here);
        else if (Guide != null) CloseGuide();
        RefreshSearch();
    }

    void ClearEverything()
    {
        _snapshot = new VaultSnapshot();
        _library = GuideLibrary.Empty;
        _backlinks = null;
        Games.Clear();
        GuideRows.Clear();
        SelectedGame = null;
        CloseGuide();
    }

    // =====================================================================
    // Games
    // =====================================================================

    public ObservableCollection<GameRow> Games { get; } = new();

    string _gameFilter = "";
    public string GameFilter
    {
        get => _gameFilter;
        set
        {
            this.RaiseAndSetIfChanged(ref _gameFilter, value);
            RefreshGames();
        }
    }

    /// <summary>A library game the user asked to write about that has no folder yet.</summary>
    LibraryItem? _pendingItem;

    GameRow? _selectedGame;
    public GameRow? SelectedGame
    {
        get => _selectedGame;
        set
        {
            if (value == null && Games.Count > 0 && _selectedGame != null && Games.Any(g => g.Key == _selectedGame.Key))
                return; // a list rebuild clears the selection for a moment; keep what was chosen
            this.RaiseAndSetIfChanged(ref _selectedGame, value);
            this.RaisePropertyChanged(nameof(HasGame));
            this.RaisePropertyChanged(nameof(GameIdText));
            this.RaisePropertyChanged(nameof(GameStoresText));
            this.RaisePropertyChanged(nameof(GameIsLocal));
            this.RaisePropertyChanged(nameof(CanFixGame));
            this.RaisePropertyChanged(nameof(GameWikidataUrl));
            RefreshGuideRows();
            GameChangedForSite();
            if (value != null && Guide != null && Guide.Game?.Id.Value != value.Game?.Id.Value) CloseGuide();
            if (value?.Game != null) _ = RetryLocalAsync(value);
        }
    }

    public bool HasGame => SelectedGame != null;
    public bool HasNoGames => IsReady && Games.Count == 0;

    public string GameIdText => SelectedGame?.Game?.Id.Value ?? "";
    public bool GameIsLocal => SelectedGame?.Game?.Id.IsLocal == true;
    public bool CanFixGame => SelectedGame?.Game != null;
    public string? GameWikidataUrl => SelectedGame?.Game?.Id.WikidataUrl;

    public string GameStoresText => SelectedGame?.Game is { } g
        ? string.Join(", ", g.Stores.Select(s => StoreKeys.Display(s.Store)).Distinct())
        : SelectedGame?.Item is { } item
            ? string.Join(", ", item.Sources.Select(s => s.DisplayName()))
            : "";

    public LibraryItem? ItemFor(VaultGame game)
    {
        var keys = game.Stores.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        return _libraryItems().FirstOrDefault(i =>
            StoreKeysOf(i).Any(keys.Contains) ||
            _services.GameIds.Known(i) == game.Id);
    }

    /// <summary>
    /// The store listings that say which game this is. A custom game's number only means
    /// something in the library that gave it, so it never ties a game to a vault folder:
    /// a vault from another computer would otherwise claim an unrelated game.
    /// </summary>
    static IEnumerable<string> StoreKeysOf(LibraryItem item) => item.Entries
        .Where(e => e.Source != GameSource.Custom)
        .Select(e => StoreKeys.Of(e.Source) + ":" + e.SourceId);

    VaultGame? GameFor(LibraryItem item)
    {
        var keys = StoreKeysOf(item).ToHashSet(StringComparer.Ordinal);
        var known = _services.GameIds.Known(item);
        return _snapshot.Games.FirstOrDefault(g => known != null && g.Id == known)
               ?? _snapshot.Games.FirstOrDefault(g => g.Stores.Any(s => keys.Contains(s.Key)));
    }

    LibraryItem? RunningItem()
    {
        if (_services.Running.Current is not { } running) return null;
        var items = _libraryItems();
        return items.FirstOrDefault(i => running.EntryKey != null && i.Entries.Any(e => e.Key == running.EntryKey))
               ?? items.FirstOrDefault(i => running.Title != null &&
                                            TitleNormalizer.Normalize(i.Title) == TitleNormalizer.Normalize(running.Title));
    }

    void RefreshGames()
    {
        if (_vault == null) return;
        var selected = SelectedGame?.Key;
        var runningItem = RunningItem();
        var runningGame = runningItem != null ? GameFor(runningItem) : null;

        var rows = new List<GameRow>();
        foreach (var game in _snapshot.Games)
        {
            rows.Add(new GameRow
            {
                Title = game.Title,
                Game = game,
                Item = ItemFor(game),
                Count = game.Guides.Count,
                IsRunning = runningGame == game,
                LastEdited = game.Guides.Select(g => g.Updated).DefaultIfEmpty(DateTime.MinValue).Max(),
            });
        }

        // The running game is listed whether or not it has guides, and so is a game
        // the user just asked to write about.
        foreach (var item in new[] { runningItem, _pendingItem })
        {
            if (item == null || GameFor(item) != null || rows.Any(r => r.Item == item)) continue;
            rows.Add(new GameRow { Title = item.Title, Item = item, IsRunning = item == runningItem, LastEdited = DateTime.MaxValue });
        }

        var filter = GameFilter.Trim();
        var ordered = rows
            .Where(r => filter.Length == 0 || r.IsRunning || r.Title.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.IsRunning)
            .ThenByDescending(r => r.LastEdited)
            .ThenBy(r => r.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        Games.Clear();
        foreach (var row in ordered) Games.Add(row);
        _selectedGame = Games.FirstOrDefault(g => g.Key == selected);
        this.RaisePropertyChanged(nameof(SelectedGame));
        this.RaisePropertyChanged(nameof(HasGame));
        this.RaisePropertyChanged(nameof(GameIdText));
        this.RaisePropertyChanged(nameof(GameStoresText));
        this.RaisePropertyChanged(nameof(GameIsLocal));
        this.RaisePropertyChanged(nameof(CanFixGame));
        this.RaisePropertyChanged(nameof(GameWikidataUrl));
        this.RaisePropertyChanged(nameof(HasNoGames));
        RefreshGuideRows();
    }

    /// <summary>From the library's "Write a guide": brings the game up here, ready for a new guide.</summary>
    public async Task StartGuideForAsync(LibraryItem item)
    {
        if (!IsReady)
        {
            _pendingItem = item;
            return;
        }
        if (IsEditing && !FinishEditing()) return;
        var game = GameFor(item);
        if (game == null) _pendingItem = item;
        RefreshGames();
        SelectedGame = Games.FirstOrDefault(r => game != null ? r.Game == game : r.Item == item);
        if (SelectedGame != null) await NewGuideAsync();
    }

    async Task RetryLocalAsync(GameRow row)
    {
        if (row.Game is not { Id.IsLocal: true } game || row.Item is not { } item || _vault == null) return;
        try
        {
            if (await _services.GameIds.RetryLocalAsync(item) is not { } resolved) return;
            _post(() =>
            {
                if (_vault == null || IsEditing) return;
                try
                {
                    _vault.RemapGame(game, resolved);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return;
                }
                Reload();
                SelectedGame = Games.FirstOrDefault(g => g.Game?.Id == resolved) ?? SelectedGame;
            });
        }
        catch
        {
            // A lookup that fails changes nothing; it is tried again another day.
        }
    }

    string _gameIdInput = "";
    /// <summary>"Wrong game?": a Wikidata id or address pasted by the user.</summary>
    public string GameIdInput { get => _gameIdInput; set => this.RaiseAndSetIfChanged(ref _gameIdInput, value); }

    void ApplyGameId()
    {
        if (_vault == null || SelectedGame?.Game is not { } game) return;
        if (GameId.FromUserInput(GameIdInput) is not { } id)
        {
            Notice = "That is not a Wikidata id. Paste something like Q59756366, or the address of the game's Wikidata page.";
            return;
        }
        Remap(game, id);
        GameIdInput = "";
    }

    /// <summary>Drops a wrong match: the game goes back to a local id until a right one is found.</summary>
    void ClearGameId()
    {
        if (_vault == null || SelectedGame?.Game is not { Id.IsLocal: false } game) return;
        Remap(game, GameId.NewLocal());
    }

    void Remap(VaultGame game, GameId id)
    {
        if (IsEditing && !FinishEditing()) return;
        var item = ItemFor(game);
        try
        {
            _vault!.RemapGame(game, id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "The game's folder could not be changed: " + ex.Message;
            return;
        }
        if (item != null) _services.GameIds.Remember(item, id);
        Notice = null;
        Reload();
        SelectedGame = Games.FirstOrDefault(g => g.Game?.Id == id);
    }

    // =====================================================================
    // A game's guides
    // =====================================================================

    public ObservableCollection<GuideRow> GuideRows { get; } = new();

    public bool HasNoGuides => HasGame && GuideRows.Count == 0;

    void RefreshGuideRows()
    {
        GuideRows.Clear();
        if (SelectedGame?.Game is { } game)
        {
            foreach (var guide in game.Guides.OrderByDescending(g => g.Updated))
                GuideRows.Add(new GuideRow { Guide = guide });
            foreach (var damaged in game.Damaged)
                GuideRows.Add(new GuideRow { Damaged = damaged });
        }
        this.RaisePropertyChanged(nameof(HasNoGuides));
        RefreshSiteRows();
    }

    bool _isBusy;
    public bool IsBusy { get => _isBusy; private set => this.RaiseAndSetIfChanged(ref _isBusy, value); }

    public ReactiveCommand<Unit, Unit> NewGuideCommand { get; }
    public ReactiveCommand<GuideRow, Unit> OpenGuideCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseGuideCommand { get; }

    /// <summary>Starts a guide for the selected game and opens it for editing.</summary>
    public async Task NewGuideAsync()
    {
        if (_vault == null || SelectedGame is not { } row || IsBusy) return;
        if (IsEditing && !FinishEditing()) return;
        IsBusy = true;
        try
        {
            var item = row.Item;
            var game = row.Game;
            if (game == null)
            {
                if (item == null) return;
                // Only now, when a guide is first written for it, is the game looked up.
                var id = await _services.GameIds.ResolveAsync(item);
                // The lookup can take seconds; whatever was opened for editing meanwhile is saved first.
                if (IsEditing && !FinishEditing()) return;
                game = _vault.EnsureGame(id, item.Title, PlayedOnPicker.Listings(item));
            }
            else if (item != null)
            {
                game = _vault.EnsureGame(game.Id, game.Title, PlayedOnPicker.Listings(item));
            }

            var played = item != null
                ? PlayedOnPicker.Pick(item, _services.Running.Current?.EntryKey, _services.PlayHistory.LastEntryKey(item.Title))
                : game.Stores.Count > 0 ? PlayedOnPicker.For(game.Stores[0]) : new PlayedOn();

            var guide = _vault.CreateGuide(game, "Untitled guide", played);
            var first = new GuideEntry { Id = "e1", Title = "First entry" };
            guide.Entries.Add(first);
            _vault.SaveGuide(guide, touch: false);

            _pendingItem = null;
            Reload();
            SelectedGame = Games.FirstOrDefault(g => g.Game?.Id == game.Id);
            Go(new GuideLocation(guide.Id, "e1"));
            StartEditing();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = "The guide could not be created: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // =====================================================================
    // The open guide
    // =====================================================================

    VaultGuide? _guide;
    public VaultGuide? Guide
    {
        get => _guide;
        private set
        {
            this.RaiseAndSetIfChanged(ref _guide, value);
            this.RaisePropertyChanged(nameof(HasGuide));
            this.RaisePropertyChanged(nameof(ShowGuideList));
            this.RaisePropertyChanged(nameof(IsReading));
            RaiseGuideHeader();
            GuideChangedForSite();
        }
    }

    public bool HasGuide => Guide != null;
    public bool ShowGuideList => Guide == null;

    void RaiseGuideHeader()
    {
        this.RaisePropertyChanged(nameof(GuideTitle));
        this.RaisePropertyChanged(nameof(GuideSummary));
        this.RaisePropertyChanged(nameof(HasGuideSummary));
        this.RaisePropertyChanged(nameof(PlayedOnText));
        this.RaisePropertyChanged(nameof(HasPlayedOn));
        this.RaisePropertyChanged(nameof(RevisionText));
        this.RaisePropertyChanged(nameof(UpdatedText));
        this.RaisePropertyChanged(nameof(AuthorText));
    }

    public string GuideTitle => Guide?.Title ?? "";
    public string? GuideSummary => Guide?.Summary;
    public bool HasGuideSummary => !string.IsNullOrWhiteSpace(GuideSummary);

    /// <summary>"Steam, Hades, version 1.38290": where the author was playing.</summary>
    public string PlayedOnText
    {
        get
        {
            if (Guide?.PlayedOn is not { IsEmpty: false } p) return "";
            var parts = new List<string>();
            if (p.Store != null) parts.Add(StoreKeys.Display(p.Store));
            if (!string.IsNullOrWhiteSpace(p.Edition)) parts.Add(p.Edition!);
            if (!string.IsNullOrWhiteSpace(p.GameVersion)) parts.Add("version " + p.GameVersion);
            return string.Join(", ", parts);
        }
    }

    public bool HasPlayedOn => PlayedOnText.Length > 0;
    public string RevisionText => Guide == null ? "" : "Revision " + Guide.Revision;
    public string UpdatedText => Guide == null ? "" : "Edited " + GuideText.Day(Guide.Updated);
    public string AuthorText => string.IsNullOrWhiteSpace(Guide?.Author.Name) ? "" : "By " + Guide!.Author.Name;

    public ObservableCollection<OutlineRow> Outline { get; } = new();
    public ObservableCollection<SectionRow> Sections { get; } = new();
    public ObservableCollection<PlaceRow> OnThisPage { get; } = new();
    public ObservableCollection<PlaceRow> ReferredBy { get; } = new();

    public bool HasOnThisPage => OnThisPage.Count > 0 && !IsEditing;
    public bool HasReferredBy => ReferredBy.Count > 0 && !IsEditing;
    public bool ShowAside => (OnThisPage.Count > 0 || ReferredBy.Count > 0) && !IsEditing && HasGuide;
    public bool HasNoEntries => HasGuide && Outline.Count == 0 && !IsEditing;

    OutlineRow? _current;
    /// <summary>The entry being read or edited; null when the whole guide is shown or it has none.</summary>
    public OutlineRow? Current
    {
        get => _current;
        private set
        {
            if (_current != null) _current.IsCurrent = false;
            this.RaiseAndSetIfChanged(ref _current, value);
            if (_current != null) _current.IsCurrent = true;
            this.RaisePropertyChanged(nameof(HasCurrent));
        }
    }

    public bool HasCurrent => Current != null;
    string? CurrentEntryId => Current?.Entry.Id;

    bool _wholeGuide;
    /// <summary>Everything on one page instead of one entry at a time.</summary>
    public bool WholeGuide
    {
        get => _wholeGuide;
        set
        {
            this.RaiseAndSetIfChanged(ref _wholeGuide, value);
            if (!IsEditing) BuildReader();
        }
    }

    string? _previousTitle, _nextTitle;
    public string? PreviousTitle { get => _previousTitle; private set { this.RaiseAndSetIfChanged(ref _previousTitle, value); this.RaisePropertyChanged(nameof(HasPrevious)); } }
    public string? NextTitle { get => _nextTitle; private set { this.RaiseAndSetIfChanged(ref _nextTitle, value); this.RaisePropertyChanged(nameof(HasNext)); } }
    public bool HasPrevious => PreviousTitle != null && !WholeGuide;
    public bool HasNext => NextTitle != null && !WholeGuide;

    public ReactiveCommand<OutlineRow, Unit> SelectEntryCommand { get; }
    public ReactiveCommand<OutlineRow, Unit> ToggleExpandCommand { get; }
    public ReactiveCommand<GuideLocation, Unit> GoToCommand { get; }
    public ReactiveCommand<string, Unit> OpenLinkCommand { get; }
    public ReactiveCommand<string, Unit> OpenImageCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseLightboxCommand { get; }
    public ReactiveCommand<Unit, Unit> BackCommand { get; }
    public ReactiveCommand<Unit, Unit> ForwardCommand { get; }
    public ReactiveCommand<Unit, Unit> PreviousCommand { get; }
    public ReactiveCommand<Unit, Unit> NextCommand { get; }
    public ReactiveCommand<SectionRow, Unit> RevealCommand { get; }

    /// <summary>Raised after the reader changes: the anchor to bring into view, or null for the top.</summary>
    public event Action<string?>? ScrollRequested;

    string? _lightboxPath;
    /// <summary>The picture shown large over the reader, or null.</summary>
    public string? LightboxPath
    {
        get => _lightboxPath;
        private set
        {
            this.RaiseAndSetIfChanged(ref _lightboxPath, value);
            this.RaisePropertyChanged(nameof(HasLightbox));
        }
    }

    public bool HasLightbox => LightboxPath != null;

    /// <summary>Whether a guide: target leads somewhere, asked by the renderer for each link it draws.</summary>
    public Func<string, bool> LinkCheck => target =>
        Guide != null && GuideLinks.Resolve(target, Guide, _library) != null;

    public bool CanGoBack => _historyAt > 0;
    public bool CanGoForward => _historyAt >= 0 && _historyAt < _history.Count - 1;

    /// <summary>Takes the reader somewhere and remembers it for Back.</summary>
    public void Go(GuideLocation location, bool remember = true)
    {
        if (IsEditing && !FinishEditing()) return;
        if (!Show(location)) return;

        // What is remembered is where the reader actually landed.
        var landed = new GuideLocation(Guide!.Id, CurrentEntryId, location.Anchor);
        if (remember && (_historyAt < 0 || _history[_historyAt] != landed))
        {
            _history.RemoveRange(_historyAt + 1, _history.Count - _historyAt - 1);
            _history.Add(landed);
            _historyAt = _history.Count - 1;
        }
        RaiseHistory();
    }

    void RaiseHistory()
    {
        this.RaisePropertyChanged(nameof(CanGoBack));
        this.RaisePropertyChanged(nameof(CanGoForward));
    }

    void Step(int by)
    {
        var at = _historyAt + by;
        while (at >= 0 && at < _history.Count)
        {
            if (_library.Guide(_history[at].Guide) != null)
            {
                _historyAt = at;
                Go(_history[at], remember: false);
                return;
            }
            at += by; // a guide deleted since: skip over it
        }
    }

    /// <summary>Puts a place on screen without touching history. False when it no longer exists.</summary>
    bool Show(GuideLocation location)
    {
        var guide = _library.Guide(location.Guide);
        if (guide == null)
        {
            Notice = "That guide is not in the vault any more.";
            return false;
        }

        if (Guide != guide)
        {
            Guide = guide;
            var row = Games.FirstOrDefault(g => g.Game == guide.Game);
            if (row != null && SelectedGame != row)
            {
                _selectedGame = row;
                this.RaisePropertyChanged(nameof(SelectedGame));
                RefreshGuideRows();
            }
        }
        BuildOutline();

        var target = location.EntryId != null ? Outline.FirstOrDefault(r => r.Entry.Id == location.EntryId) : null;
        Current = target ?? Outline.FirstOrDefault();
        ExpandTo(Current);
        BuildReader();
        RebuildIndex();
        this.RaisePropertyChanged(nameof(ScopeIsGuide));
        this.RaisePropertyChanged(nameof(ScopeIsGame));
        ScrollRequested?.Invoke(target != null ? location.Anchor : null);
        return true;
    }

    void CloseGuide()
    {
        if (IsEditing && !FinishEditing()) return;
        Guide = null;
        Current = null;
        Outline.Clear();
        Sections.Clear();
        OnThisPage.Clear();
        ReferredBy.Clear();
        _outlineNodes = new List<OutlineNode>();
        RaiseReaderShape();
        RefreshSearch();
    }

    void BuildOutline()
    {
        var collapsed = Outline.Where(r => !r.IsExpanded).Select(r => r.Entry.Id).ToHashSet(StringComparer.Ordinal);
        Outline.Clear();
        if (Guide == null) return;
        _outlineNodes = GuideOutline.Build(Guide, _library);

        void Add(OutlineNode node, OutlineRow? parent)
        {
            var row = new OutlineRow
            {
                Node = node,
                Parent = parent,
                Title = node.Entry.Title,
                IsExpanded = !collapsed.Contains(node.Entry.Id),
            };
            Outline.Add(row);
            foreach (var child in node.Children) Add(child, row);
        }

        foreach (var node in _outlineNodes) Add(node, null);
        ApplyShown();
    }

    void ApplyShown()
    {
        foreach (var row in Outline)
        {
            var shown = true;
            for (var p = row.Parent; p != null; p = p.Parent) shown &= p.IsExpanded;
            row.IsShown = shown;
        }
    }

    void ToggleExpand(OutlineRow row)
    {
        row.IsExpanded = !row.IsExpanded;
        ApplyShown();
    }

    void ExpandTo(OutlineRow? row)
    {
        for (var p = row?.Parent; p != null; p = p.Parent) p.IsExpanded = true;
        ApplyShown();
    }

    void StepEntry(int by)
    {
        if (Guide == null || Current == null) return;
        var at = Outline.IndexOf(Current) + by;
        if (at >= 0 && at < Outline.Count) Go(new GuideLocation(Guide.Id, Outline[at].Entry.Id));
    }

    SectionRow Section(OutlineRow row) => new()
    {
        EntryId = row.Entry.Id,
        Number = row.Number,
        Title = row.Entry.Title,
        Markdown = _library.Body(Guide!, row.Entry),
        Folder = Guide!.Folder,
        Depth = row.Depth,
        Spoiler = row.Entry.Spoiler,
        Tags = row.Entry.Tags.ToList(),
        Children = string.IsNullOrWhiteSpace(_library.Body(Guide!, row.Entry))
            ? row.Node.Children.Select(c => new PlaceRow(c.Number + "  " + c.Entry.Title, null,
                new GuideLocation(Guide!.Id, c.Entry.Id))).ToList()
            : Array.Empty<PlaceRow>(),
    };

    void BuildReader()
    {
        Sections.Clear();
        OnThisPage.Clear();
        ReferredBy.Clear();
        PreviousTitle = NextTitle = null;

        if (Guide != null)
        {
            if (WholeGuide)
            {
                foreach (var row in Outline) Sections.Add(Section(row));
            }
            else if (Current != null)
            {
                Sections.Add(Section(Current));
                var at = Outline.IndexOf(Current);
                if (at > 0) PreviousTitle = Outline[at - 1].Number + "  " + Outline[at - 1].Entry.Title;
                if (at < Outline.Count - 1) NextTitle = Outline[at + 1].Number + "  " + Outline[at + 1].Entry.Title;

                foreach (var h in Current.Node.Headings)
                    OnThisPage.Add(new PlaceRow(h.Text, null, new GuideLocation(Guide.Id, Current.Entry.Id, h.Anchor)));

                _backlinks ??= GuideLinks.Backlinks(_library);
                // This guide's own references first, then those from elsewhere.
                foreach (var source in _backlinks[(Guide.Id, Current.Entry.Id)].OrderBy(b => b.Guide.Id == Guide.Id ? 0 : 1))
                    ReferredBy.Add(new PlaceRow(source.Entry.Title,
                        source.Guide.Id == Guide.Id ? null : source.Guide.Title,
                        new GuideLocation(source.Guide.Id, source.Entry.Id)));
            }
        }
        RaiseReaderShape();
    }

    void RaiseReaderShape()
    {
        this.RaisePropertyChanged(nameof(HasOnThisPage));
        this.RaisePropertyChanged(nameof(HasReferredBy));
        this.RaisePropertyChanged(nameof(ShowAside));
        this.RaisePropertyChanged(nameof(HasNoEntries));
        this.RaisePropertyChanged(nameof(HasPrevious));
        this.RaisePropertyChanged(nameof(HasNext));
        this.RaisePropertyChanged(nameof(LinkCheck));
    }

    void OpenLink(string target)
    {
        if (!GuideLink.IsGuideTarget(target))
        {
            if (Views.Guides.MarkdownView.IsWebLink(target)) Launcher.OpenUrl(target);
            return;
        }
        if (IsEditing || Guide == null) return; // the preview shows links; it does not leave the entry being written
        if (GuideLinks.Resolve(target, Guide, _library) is { } to)
            Go(new GuideLocation(to.Guide.Id, to.Entry?.Id, to.Anchor));
    }

    // =====================================================================
    // Index and search
    // =====================================================================

    bool _showIndex;
    public bool ShowIndex
    {
        get => _showIndex;
        set
        {
            this.RaiseAndSetIfChanged(ref _showIndex, value);
            this.RaisePropertyChanged(nameof(ShowOutline));
            RebuildIndex();
        }
    }

    public bool ShowOutline => !ShowIndex;

    GuideScope _scope = GuideScope.Guide;
    /// <summary>How far the index and search reach: this guide, this game, or the whole vault.</summary>
    public GuideScope Scope
    {
        get => _scope;
        set
        {
            this.RaiseAndSetIfChanged(ref _scope, value);
            this.RaisePropertyChanged(nameof(ScopeIsGuide));
            this.RaisePropertyChanged(nameof(ScopeIsGame));
            this.RaisePropertyChanged(nameof(ScopeIsVault));
            RebuildIndex();
            RefreshSearch();
        }
    }

    public bool ScopeIsGuide => Scope == GuideScope.Guide && Guide != null;
    /// <summary>With no guide open, "this guide" has nothing to mean and the game stands in for it.</summary>
    public bool ScopeIsGame => Scope == GuideScope.Game || (Scope == GuideScope.Guide && Guide == null);
    public bool ScopeIsVault => Scope == GuideScope.Vault;

    public ObservableCollection<IndexGroupRow> Index { get; } = new();
    public ObservableCollection<HitRow> Hits { get; } = new();

    public ReactiveCommand<Unit, Unit> ShowOutlineCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowIndexCommand { get; }
    public ReactiveCommand<string, Unit> SetScopeCommand { get; }
    public ReactiveCommand<HitRow, Unit> OpenHitCommand { get; }

    PlaceRow Place(VaultGuide guide, GuideEntry? entry)
    {
        var sameGuide = Guide != null && guide.Id == Guide.Id;
        return entry == null
            ? new PlaceRow(guide.Title, sameGuide ? "This guide" : guide.Game?.Title, new GuideLocation(guide.Id))
            : new PlaceRow(entry.Title, sameGuide ? null : guide.Title, new GuideLocation(guide.Id, entry.Id));
    }

    void RebuildIndex()
    {
        Index.Clear();
        if (!ShowIndex || Guide == null) return;
        foreach (var group in GuideIndex.Build(_library, Scope, Guide).GroupBy(t => t.Letter))
            Index.Add(new IndexGroupRow(group.Key,
                group.Select(t => new IndexTermRow(t.Term,
                    t.Places.OrderBy(p => p.Guide.Id == Guide.Id ? 0 : 1).Select(p => Place(p.Guide, p.Entry)).ToList())).ToList()));
    }

    string _query = "";
    public string Query
    {
        get => _query;
        set
        {
            this.RaiseAndSetIfChanged(ref _query, value);
            RefreshSearch();
        }
    }

    public bool IsSearching => Query.Trim().Length > 0;
    public bool HasNoHits => IsSearching && Hits.Count == 0;
    public bool ShowBrowse => !IsSearching;

    void RefreshSearch()
    {
        Hits.Clear();
        if (IsSearching)
        {
            // With no guide open there is no "this guide"; look through the game or the vault instead.
            var current = Guide ?? SelectedGame?.Game?.Guides.FirstOrDefault();
            var scope = Guide == null && Scope == GuideScope.Guide ? GuideScope.Game : Scope;
            if (current == null) scope = GuideScope.Vault;
            foreach (var hit in GuideSearch.Find(_library, scope, current, Query))
            {
                var sameGuide = Guide != null && hit.Guide.Id == Guide.Id;
                Hits.Add(new HitRow(hit.Entry?.Title ?? hit.Guide.Title,
                    hit.Entry == null ? hit.Guide.Game?.Title : sameGuide ? null : hit.Guide.Title,
                    hit.Snippet, new GuideLocation(hit.Guide.Id, hit.Entry?.Id)));
            }
        }
        this.RaisePropertyChanged(nameof(ScopeIsGuide));
        this.RaisePropertyChanged(nameof(ScopeIsGame));
        this.RaisePropertyChanged(nameof(IsSearching));
        this.RaisePropertyChanged(nameof(HasNoHits));
        this.RaisePropertyChanged(nameof(ShowBrowse));
    }

    // =====================================================================
    // Wrong game?
    // =====================================================================

    public ReactiveCommand<Unit, Unit> ApplyGameIdCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearGameIdCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenVaultFolderCommand { get; }

    /// <summary>Polls Steam for a game started outside Cogas. The view calls this on a slow timer while the tab shows.</summary>
    public void PollRunning() => _services.Running.Poll();
}
