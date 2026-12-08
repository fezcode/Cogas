using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using System.Reactive.Linq;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class LibraryViewModel : ViewModelBase
{
    readonly AppServices _services;
    readonly StartupStatus _startup;
    List<GameItemViewModel> _all = new();

    // The cover grids wrap, and a wrapping panel cannot virtualize, so every game in
    // Items is a fully built tile. Items therefore holds only the first pages of the
    // filtered list and grows as the user scrolls; dumping all ~900 in at once is
    // what made opening the library freeze.
    List<GameItemViewModel> _filtered = new();
    const int PageSize = 60;

    /// <summary>Raised after every scan with the per-platform game counts.</summary>
    public event Action<Dictionary<Models.GameSource, int>>? ScanCompleted;

    /// <summary>Games in the library after the last scan, before any filtering.</summary>
    public int TotalGames => _all.Count;

    /// <summary>Everything the last scan found, unfiltered — the profile page reads
    /// its statistics from here.</summary>
    public IReadOnlyList<GameItemViewModel> AllGames => _all;

    // ---- recently played ----

    /// <summary>Games Cogas has launched, most recent first, resolved to library entries.</summary>
    public ObservableCollection<GameItemViewModel> RecentlyPlayed { get; } = new();

    public event Action? RecentlyPlayedChanged;

    bool _hasRecentlyPlayed;
    public bool HasRecentlyPlayed
    {
        get => _hasRecentlyPlayed;
        private set => this.RaiseAndSetIfChanged(ref _hasRecentlyPlayed, value);
    }

    const int RecentlyPlayedShown = 6;

    public void RefreshRecentlyPlayed() => PublishRecentlyPlayed(_services.PlayHistory.Recent());

    /// <summary>
    /// Resolves play history against the current library. UI thread only — a scan
    /// passes in history it already read on a worker thread.
    /// </summary>
    void PublishRecentlyPlayed(List<PlayRecord> recent)
    {
        var byTitle = _all.ToDictionary(g => TitleNormalizer.Normalize(g.Title), g => g, StringComparer.Ordinal);

        RecentlyPlayed.Clear();
        foreach (var record in recent)
        {
            // A game that has since been uninstalled or removed simply drops out of
            // the list; its history stays in case it comes back.
            if (!byTitle.TryGetValue(record.TitleNorm, out var game)) continue;
            RecentlyPlayed.Add(game);
            if (RecentlyPlayed.Count >= RecentlyPlayedShown) break;
        }

        HasRecentlyPlayed = RecentlyPlayed.Count > 0;
        RecentlyPlayedChanged?.Invoke();
    }

    // ---- collections ----

    public ObservableCollection<CollectionViewModel> Collections { get; } = new();

    /// <summary>Raised when collections change, so the sidebar can re-render.</summary>
    public event Action? CollectionsChanged;

    CollectionViewModel? _activeCollection;
    long? _activeCollectionId;
    /// <summary>When set, the library shows only games in this collection.</summary>
    public CollectionViewModel? ActiveCollection
    {
        get => _activeCollection;
        set
        {
            // A saved ID may still be waiting for the first scan. Clearing the
            // filter before then must clear that pending selection as well.
            if (ReferenceEquals(_activeCollection, value) && _activeCollectionId == value?.Id) return;
            _activeCollectionId = value?.Id;
            _services.Settings.Set("library.collection", _activeCollectionId?.ToString(CultureInfo.InvariantCulture));
            foreach (var c in Collections) c.IsActive = ReferenceEquals(c, value);
            this.RaiseAndSetIfChanged(ref _activeCollection, value);
            this.RaisePropertyChanged(nameof(HasActiveCollection));
            this.RaisePropertyChanged(nameof(ActiveCollectionName));
            ApplyFilter();
        }
    }

    public bool HasActiveCollection => ActiveCollection != null;
    public string ActiveCollectionName => ActiveCollection?.Name ?? "";

    /// <summary>
    /// Rereads the collections and re-stamps them onto the library. Used by every
    /// edit to a collection; a scan takes the two halves separately so the reading
    /// can happen on a worker thread.
    /// </summary>
    public void ReloadCollections()
    {
        StampCollections(_all, _services.Collections.Memberships());
        PublishCollections(_services.Collections.All());
        ApplyFilter();
    }

    /// <summary>
    /// Records which collections each game belongs to and gives it the command that
    /// toggles them. Touches only the game view models, so it is safe on any thread
    /// as long as those games are not on screen yet.
    /// </summary>
    void StampCollections(
        IReadOnlyList<GameItemViewModel> games, Dictionary<long, HashSet<string>> memberships)
    {
        foreach (var game in games)
        {
            game.CollectionIds.Clear();
            var key = TitleNormalizer.Normalize(game.Title);
            foreach (var (id, titles) in memberships)
                if (titles.Contains(key))
                    game.CollectionIds.Add(id);
            // Resolved lazily against the sidebar list, which may not be filled yet.
            game.CollectionNameLookup = () => Collections
                .Where(c => game.CollectionIds.Contains(c.Id))
                .Select(c => c.Name);
            game.ToggleCollectionCommand ??=
                ReactiveCommand.Create<CollectionViewModel>(c => ToggleCollection(game, c));
            game.RaiseCollectionsChanged();
        }
    }

    /// <summary>Fills the sidebar list and restores the filter. UI thread only.</summary>
    void PublishCollections(List<GameCollection> collections)
    {
        var active = _activeCollectionId;

        Collections.Clear();
        foreach (var c in collections)
            Collections.Add(new CollectionViewModel(c)
            {
                RenameCommand = AskRenameCollectionCommand,
                DeleteCommand = AskDeleteCollectionCommand,
                ClearFilterCommand = ClearCollectionFilterCommand,
            });

        _activeCollection = active == null ? null : Collections.FirstOrDefault(c => c.Id == active);
        _activeCollectionId = _activeCollection?.Id;
        if (_activeCollectionId != active) _services.Settings.Set("library.collection", null);
        foreach (var c in Collections) c.IsActive = _activeCollection != null && c.Id == _activeCollection.Id;
        this.RaisePropertyChanged(nameof(ActiveCollection));
        this.RaisePropertyChanged(nameof(HasActiveCollection));
        this.RaisePropertyChanged(nameof(ActiveCollectionName));

        CollectionsChanged?.Invoke();
    }

    public ObservableCollection<GameItemViewModel> Items { get; } = new();

    public List<string> Filters { get; } = new()
    {
        "All Platforms", "Steam", "Xbox", "EA App", "Epic Games", "GOG", "Ubisoft", "Battle.net", "Custom",
        // Not a platform, but it lives in the platform dropdown because it slices the
        // same axis: which store(s) a game came from.
        "Owned on 2+ Stores",
    };

    /// <summary>"All Genres" plus every genre the store metadata knows, rebuilt after
    /// each metadata load — genres arrive with the scores, not with the scan.</summary>
    public ObservableCollection<string> GenreOptions { get; } = new() { "All Genres" };

    string _selectedGenre = "All Genres";
    public string SelectedGenre
    {
        get => _selectedGenre;
        set
        {
            // ComboBox can briefly clear SelectedItem while its options change.
            if (string.IsNullOrWhiteSpace(value) || _selectedGenre == value) return;
            _services.Settings.Set("library.genre", value);
            this.RaiseAndSetIfChanged(ref _selectedGenre, value);
        }
    }

    void RefreshGenreOptions()
    {
        var genres = _all
            .SelectMany(g => g.StoreMeta?.Genres ?? (IReadOnlyList<string>)Array.Empty<string>())
            // Metadata can be missing or still unavailable. Keep the user's
            // selection even when it currently matches no games.
            .Prepend(SelectedGenre)
            .Where(g => g != "All Genres")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g, StringComparer.OrdinalIgnoreCase)
            .ToList();

        genres.Insert(0, "All Genres");
        foreach (var old in GenreOptions.Where(g => !genres.Contains(g)).ToList())
            GenreOptions.Remove(old);
        for (int i = 0; i < genres.Count; i++)
            if (!GenreOptions.Contains(genres[i])) GenreOptions.Insert(i, genres[i]);

        // Restoring the same genre does not raise a selection change, but its
        // matching games only became known when metadata finished loading.
        ApplyFilter();
    }

    public List<string> SortOptions { get; } = new()
    {
        "Title (A → Z)",
        "Title (Z → A)",
        "Disk Size (Largest First)",
        "Disk Size (Smallest First)",
        "Review Score (Highest)",
        "Last Played",
        "Hours Played (Most)",
        "Hours Played (Least)",
        // No "Installed First": every entry a provider reports is installed, so the
        // key is constant unless an account sync has added owned-but-missing games,
        // and the "Installed only" checkbox covers that case better anyway.
        "Platform / Store",
    };

    /// <summary>Drives the search box's own placeholder — see the note in App.axaml.</summary>
    public bool SearchIsEmpty => string.IsNullOrEmpty(SearchText);

    string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (value == null || _searchText == value) return;
            _services.Settings.Set("library.search", value);
            this.RaiseAndSetIfChanged(ref _searchText, value);
            this.RaisePropertyChanged(nameof(SearchIsEmpty));
        }
    }

    string _selectedFilter = "All Platforms";
    public string SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (!Filters.Contains(value) || _selectedFilter == value) return;
            _services.Settings.Set("library.platform", value);
            this.RaiseAndSetIfChanged(ref _selectedFilter, value);
        }
    }

    string _selectedSort = "Title (A → Z)";
    public string SelectedSort
    {
        get => _selectedSort;
        set
        {
            if (!SortOptions.Contains(value) || _selectedSort == value) return;
            _services.Settings.Set("library.sort", value);
            this.RaiseAndSetIfChanged(ref _selectedSort, value);
        }
    }

    bool _installedOnly;
    public bool InstalledOnly
    {
        get => _installedOnly;
        set
        {
            if (_installedOnly == value) return;
            _services.Settings.Set("library.installed_only", value ? "1" : "0");
            this.RaiseAndSetIfChanged(ref _installedOnly, value);
        }
    }

    string _status = "";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    string _filterText = "";
    /// <summary>What the toolbar is narrowing the grid to and how many games survive
    /// it — "120 shown · Steam · Action · installed only". Shown beside the title so
    /// a filtered library never passes for the whole one. Empty when nothing narrows.</summary>
    public string FilterText
    {
        get => _filterText;
        private set
        {
            this.RaiseAndSetIfChanged(ref _filterText, value);
            this.RaisePropertyChanged(nameof(HasFilter));
        }
    }

    public bool HasFilter => FilterText.Length > 0;

    /// <summary>
    /// Drops every narrowing at once — the collection, the platform, the genre, the
    /// installed toggle and the search box. Offered from the filter pill, which is
    /// the one place that names all of them together. The sort order survives: it
    /// changes what you see first, not what you can see.
    /// </summary>
    void ClearFilters()
    {
        ActiveCollection = null;
        SearchText = "";
        SelectedFilter = "All Platforms";
        SelectedGenre = "All Genres";
        InstalledOnly = false;
        ApplyFilter();
    }

    string _viewMode = "Grid";
    public string ViewMode
    {
        get => _viewMode;
        set
        {
            if (value is not ("Grid" or "Small" or "List") || _viewMode == value) return;
            _services.Settings.Set("library.view_mode", value);
            this.RaiseAndSetIfChanged(ref _viewMode, value);
            this.RaisePropertyChanged(nameof(IsGridView));
            this.RaisePropertyChanged(nameof(IsSmallView));
            this.RaisePropertyChanged(nameof(IsListView));
        }
    }

    public bool IsGridView => ViewMode == "Grid";
    public bool IsSmallView => ViewMode == "Small";
    public bool IsListView => ViewMode == "List";

    GameItemViewModel? _selected;
    public GameItemViewModel? Selected
    {
        get => _selected;
        set
        {
            this.RaiseAndSetIfChanged(ref _selected, value);
            // Achievements cost a keyed request per game, and the Steam store page a
            // throttled one, so both are fetched here - when a game is actually
            // opened - rather than during the library scan.
            if (value != null)
            {
                _ = LoadAchievementsFor(value);
                _ = LoadSteamPageFor(value);
            }
        }
    }

    async Task LoadAchievementsFor(GameItemViewModel game)
    {
        try { await game.LoadAchievementsAsync(_services.Achievements); }
        catch { }
    }

    async Task LoadSteamPageFor(GameItemViewModel game)
    {
        try { await game.LoadSteamPageAsync(_services.SteamStore); }
        catch { }
        try { await game.LoadSteamTagsAsync(_services.SteamStore); }
        catch { }
    }

    bool _busy;
    public bool Busy { get => _busy; private set => this.RaiseAndSetIfChanged(ref _busy, value); }

    /// <summary>
    /// What Cogas is working on, shared with the window's sync pill and the startup
    /// overlay. The library's progress row binds straight to it.
    /// </summary>
    public StartupStatus Startup => _startup;

    public ReactiveCommand<Unit, Unit> RescanCommand { get; }
    public ReactiveCommand<Unit, Unit> AddGameCommand { get; }
    public ReactiveCommand<GameItemViewModel?, Unit> LaunchCommand { get; }

    /// <summary>Asks for a new guide about a game; the Guides page answers.</summary>
    public ReactiveCommand<GameItemViewModel?, Unit> WriteGuideCommand { get; }

    /// <summary>Looks one game's scores, price and genres up again.</summary>
    public ReactiveCommand<GameItemViewModel?, Unit> SyncGameCommand { get; }

    /// <summary>Looks every game's scores, price and genres up again.</summary>
    public ReactiveCommand<Unit, Unit> SyncLibraryCommand { get; }

    bool _isSyncing;
    public bool IsSyncing { get => _isSyncing; private set => this.RaiseAndSetIfChanged(ref _isSyncing, value); }
    public event Action<GameItemViewModel>? GuideRequested;
    public ReactiveCommand<Unit, Unit> OpenBigPictureCommand { get; }
    public ReactiveCommand<Unit, Unit> RemoveCustomCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseDetailsCommand { get; }
    public ReactiveCommand<string, Unit> SetViewModeCommand { get; }
    // Take the game as a parameter: a right-click does not change the selection, so
    // a context menu must act on the tile it was opened from.
    public ReactiveCommand<GameItemViewModel, Unit> SetCoverCommand { get; }
    public ReactiveCommand<GameItemViewModel, Unit> ClearCoverCommand { get; }
    public ReactiveCommand<GameItemViewModel, Unit> EditLaunchOptionsCommand { get; }
    public ReactiveCommand<GameItemViewModel, Unit> ClearLaunchOptionsCommand { get; }

    // Collections. These take the game as a parameter for the same reason the cover
    // commands do: a right-click does not move the selection.
    public ReactiveCommand<GameItemViewModel, Unit> NewCollectionForGameCommand { get; }
    public ReactiveCommand<Unit, Unit> NewCollectionCommand { get; }
    public ReactiveCommand<Unit, Unit> ConfirmNewCollectionCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelNewCollectionCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearCollectionFilterCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearFiltersCommand { get; }
    public ReactiveCommand<Unit, Unit> ImportSteamCategoriesCommand { get; }

    // Renaming and deleting both go through a prompt rather than acting on the click,
    // so each is a pair: one command to ask, one to go through with it.
    public ReactiveCommand<CollectionViewModel, Unit> AskRenameCollectionCommand { get; }
    public ReactiveCommand<Unit, Unit> ConfirmRenameCollectionCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelRenameCollectionCommand { get; }
    public ReactiveCommand<CollectionViewModel, Unit> AskDeleteCollectionCommand { get; }
    public ReactiveCommand<Unit, Unit> ConfirmDeleteCollectionCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelDeleteCollectionCommand { get; }

    public LibraryViewModel(AppServices services, StartupStatus startup)
    {
        _services = services;
        _startup = startup;

        // Restore before bindings and reactive filtering can publish defaults.
        // Save in the setters rather than the throttled filtering subscription,
        // so closing immediately after a change still remembers it.
        var settings = services.Settings;
        var platform = settings.Get("library.platform");
        if (platform != null && Filters.Contains(platform)) _selectedFilter = platform;
        var sort = settings.Get("library.sort");
        if (sort != null && SortOptions.Contains(sort)) _selectedSort = sort;
        _installedOnly = settings.Get("library.installed_only") == "1";
        _searchText = settings.Get("library.search") ?? "";
        var mode = settings.Get("library.view_mode");
        if (mode is "Grid" or "Small" or "List") _viewMode = mode;
        var genre = settings.Get("library.genre");
        if (!string.IsNullOrWhiteSpace(genre) && genre != "All Genres")
        {
            _selectedGenre = genre;
            GenreOptions.Add(genre);
        }
        if (long.TryParse(settings.Get("library.collection"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var collectionId) && collectionId > 0)
            _activeCollectionId = collectionId;

        RescanCommand = ReactiveCommand.CreateFromTask(RescanAsync);
        AddGameCommand = ReactiveCommand.CreateFromTask(AddGameAsync);
        LaunchCommand = ReactiveCommand.Create<GameItemViewModel?>(Launch);
        WriteGuideCommand = ReactiveCommand.Create<GameItemViewModel?>(game =>
        {
            if (game != null) GuideRequested?.Invoke(game);
        });
        SyncGameCommand = ReactiveCommand.CreateFromTask<GameItemViewModel?>(SyncGameAsync);
        SyncLibraryCommand = ReactiveCommand.CreateFromTask(SyncLibraryAsync);
        OpenBigPictureCommand = ReactiveCommand.Create(OpenBigPicture);
        RemoveCustomCommand = ReactiveCommand.CreateFromTask(RemoveCustomAsync);
        CloseDetailsCommand = ReactiveCommand.Create(() => { Selected = null; });
        SetViewModeCommand = ReactiveCommand.Create<string>(mode => { ViewMode = mode; });
        SetCoverCommand = ReactiveCommand.CreateFromTask<GameItemViewModel>(SetCoverAsync);
        ClearCoverCommand = ReactiveCommand.CreateFromTask<GameItemViewModel>(ClearCoverAsync);
        EditLaunchOptionsCommand = ReactiveCommand.CreateFromTask<GameItemViewModel>(EditLaunchOptionsAsync);
        ClearLaunchOptionsCommand = ReactiveCommand.Create<GameItemViewModel>(ClearLaunchOptions);

        NewCollectionForGameCommand = ReactiveCommand.Create<GameItemViewModel>(game =>
        {
            _pendingCollectionGame = game;
            NewCollectionName = "";
            ShowNewCollection = true;
        });
        NewCollectionCommand = ReactiveCommand.Create(() =>
        {
            _pendingCollectionGame = null;
            NewCollectionName = "";
            ShowNewCollection = true;
        });
        ConfirmNewCollectionCommand = ReactiveCommand.Create(ConfirmNewCollection);
        CancelNewCollectionCommand = ReactiveCommand.Create(() => { ShowNewCollection = false; });
        ClearCollectionFilterCommand = ReactiveCommand.Create(() => { ActiveCollection = null; });
        ClearFiltersCommand = ReactiveCommand.Create(ClearFilters);
        ImportSteamCategoriesCommand = ReactiveCommand.Create(ImportSteamCategories);

        AskRenameCollectionCommand = ReactiveCommand.Create<CollectionViewModel>(AskRenameCollection);
        ConfirmRenameCollectionCommand = ReactiveCommand.Create(ConfirmRenameCollection);
        CancelRenameCollectionCommand = ReactiveCommand.Create(() => { ShowRenameCollection = false; });
        AskDeleteCollectionCommand = ReactiveCommand.Create<CollectionViewModel>(AskDeleteCollection);
        ConfirmDeleteCollectionCommand = ReactiveCommand.Create(ConfirmDeleteCollection);
        CancelDeleteCollectionCommand = ReactiveCommand.Create(() => { ShowDeleteCollection = false; });

        this.WhenAnyValue(x => x.SearchText, x => x.SelectedFilter, x => x.InstalledOnly,
                x => x.SelectedSort, x => x.SelectedGenre)
            .Throttle(TimeSpan.FromMilliseconds(80), RxApp.MainThreadScheduler)
            .Subscribe(_ => ApplyFilter());
    }

    /// <summary>
    /// Everything a scan gathers before the UI is allowed to see any of it. Built
    /// on a worker thread; the view models inside are not bound to anything yet, so
    /// they are safe to construct and fill there.
    /// </summary>
    sealed record ScannedLibrary(
        List<GameItemViewModel> Games,
        List<GameCollection> Collections,
        List<PlayRecord> Recent,
        int Installed);

    /// <summary>
    /// Rescans every platform and rebuilds the library.
    ///
    /// The window stays responsive throughout: the platform scans, the database
    /// reads and the per-game view models are all built on a worker thread, and only
    /// the final handover — filling the observable collections the grid and sidebar
    /// are bound to — happens on the UI thread. Progress is reported to the shared
    /// <see cref="StartupStatus"/>, which drives the startup overlay, the top-bar
    /// pill and the library's own progress row.
    /// </summary>
    public async Task RescanAsync()
    {
        if (Busy) return;
        Busy = true;
        Status = "Scanning platforms...";

        // Providers finish in any order on any thread, so both the warning list and
        // the step count have to tolerate concurrent callers.
        var warnings = new List<string>();
        try
        {
            StartupTrace.Mark("RescanAsync enter");
            _startup.BeginSteps("Scanning platforms", _services.Library.PlatformCount, "platforms");

            var items = await _services.Library.ScanAsync(
                warn: w => { lock (warnings) warnings.Add(w); },
                progress: platform => _startup.Step(platform));

            StartupTrace.Mark($"provider scan done ({items.Count} games)");
            _startup.Begin("Reading your library", $"{items.Count} games");

            var scanned = await Task.Run(
                () => StartupTrace.Time($"prepare {items.Count} games [background]", () => Prepare(items)));

            StartupTrace.Time("publish to the UI [ui]", () => Publish(items, scanned, warnings));

            // The grid has games in it, so the startup overlay has done its job.
            // Artwork and scores keep reporting through the pill behind it.
            _startup.Ready();
            StartupTrace.Mark("RescanAsync done");
            StartupTrace.Flush(_services.DataDir);

            // Deliberately not awaited: artwork and scores arrive over the network
            // long after the library is usable. Faults are swallowed here rather
            // than left unobserved on a task nobody holds.
            _ = LoadMetadataAsync(_all).ContinueWith(
                t => StartupTrace.Mark("metadata load faulted: " + t.Exception),
                TaskContinuationOptions.OnlyOnFaulted);
        }
        catch (Exception ex)
        {
            StartupTrace.Mark("RescanAsync FAILED: " + ex);
            StartupTrace.Flush(_services.DataDir);
            Status = "Scan failed: " + ex.Message;
            _startup.Fail(ex.Message);
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>
    /// The whole of a scan's aftermath, off the UI thread: the cover overrides, one
    /// view model per game, the play history and tracked-session fixups, and the
    /// collection membership stamping. Nothing here is bound yet, so nothing here
    /// needs the dispatcher.
    /// </summary>
    ScannedLibrary Prepare(List<LibraryItem> items)
    {
        var overrides = _services.CoverArt.All();
        var games = items.Select(i =>
        {
            var vm = new GameItemViewModel(i);
            // Overrides live in the database now; a bare path is one an older
            // release copied that has not been moved in yet.
            if (overrides.TryGetValue(Models.TitleNormalizer.Normalize(i.Title), out var custom) &&
                (Models.CoverRef.Is(custom) || File.Exists(custom)))
                vm.CustomCover = custom;
            return vm;
        }).ToList();

        var lastPlayed = _services.PlayHistory.LastPlayedByTitle();
        var tracked = _services.Db.SessionTotals();
        _services.LaunchOptions.Reload();
        foreach (var game in games)
        {
            var key = TitleNormalizer.Normalize(game.Title);
            if (lastPlayed.TryGetValue(key, out var played))
                game.LastPlayedUtc = played;
            if (tracked.TryGetValue(key, out var time))
                game.Tracked = time;
            if (game.LaunchEntry is { } launchable)
                game.LaunchOptions = _services.LaunchOptions.For(launchable);
        }

        var collections = _services.Collections.All();
        StampCollections(games, _services.Collections.Memberships());

        // Written here rather than after the handover so the UI thread is left with
        // nothing but the handover itself.
        _services.Settings.LastLibraryScanUtc = DateTime.UtcNow;

        return new ScannedLibrary(
            games, collections, _services.PlayHistory.Recent(), items.Count(i => i.Installed));
    }

    /// <summary>
    /// Hands a prepared scan to the UI. Everything here touches a collection the
    /// window is bound to, so it must run on the UI thread — and it is deliberately
    /// nothing but assignment.
    /// </summary>
    void Publish(List<LibraryItem> items, ScannedLibrary scanned, List<string> warnings)
    {
        _all = scanned.Games;

        PublishCollections(scanned.Collections);
        ApplyFilter();
        PublishRecentlyPlayed(scanned.Recent);

        Status = $"{items.Count} games · {scanned.Installed} installed"
                 + (warnings.Count > 0 ? " · " + string.Join(" · ", warnings) : "");

        ScanCompleted?.Invoke(items
            .SelectMany(i => i.Sources)
            .GroupBy(s => s)
            .ToDictionary(g => g.Key, g => g.Count()));
    }

    // ---- backlog value ----
    //
    // What the unplayed part of the library cost. Only games a store actually reported
    // a playtime for count: a game we know nothing about is not evidence of a backlog.

    string _backlogText = "";
    /// <summary>e.g. "12 unplayed · £284" — empty until there is something to total.</summary>
    public string BacklogText
    {
        get => _backlogText;
        private set
        {
            this.RaiseAndSetIfChanged(ref _backlogText, value);
            this.RaisePropertyChanged(nameof(HasBacklog));
        }
    }

    public bool HasBacklog => BacklogText.Length > 0;

    public void RefreshBacklogValue()
    {
        var unplayed = _all
            .Where(g => g.Item.HasStorePlaytime && g.Item.PlaytimeMinutes is <= 0)
            .Select(g => TitleNormalizer.Normalize(g.Title))
            .ToHashSet(StringComparer.Ordinal);

        if (unplayed.Count == 0) { BacklogText = ""; return; }

        var priced = _services.Db.StoreMetaPrices()
            .Where(p => unplayed.Contains(p.TitleNorm))
            .ToList();

        var count = $"{unplayed.Count} unplayed";
        if (priced.Count == 0) { BacklogText = count; return; }

        // Mixing currencies would produce a meaningless total, so the majority currency
        // wins and only its games are summed.
        var currency = priced
            .GroupBy(p => p.Currency ?? "")
            .OrderByDescending(g => g.Count())
            .First().Key;
        var total = priced.Where(p => (p.Currency ?? "") == currency).Sum(p => p.Price);

        BacklogText = $"{count} · {Symbol(currency)}{total:0}";
    }

    static string Symbol(string code) => code.ToUpperInvariant() switch
    {
        "GBP" => "£",
        "USD" => "$",
        "EUR" => "€",
        "JPY" => "¥",
        "" => "",
        _ => code + " ",
    };

    async Task SyncGameAsync(GameItemViewModel? game)
    {
        if (game == null || IsSyncing) return;
        IsSyncing = true;
        _startup.BeginSteps("Syncing " + game.Title, 1, "to fetch");
        try
        {
            await Task.Run(() => game.SyncAsync(_services.Reviews));
            RefreshBacklogValue();
            RefreshGenreOptions();
        }
        finally
        {
            _startup.Finish();
            IsSyncing = false;
        }
    }

    async Task SyncLibraryAsync()
    {
        if (IsSyncing) return;
        IsSyncing = true;
        var games = _all.ToList();
        _startup.BeginSteps("Syncing scores and prices", games.Count, "to fetch");
        try
        {
            await Task.Run(() => Task.WhenAll(games.Select(async g =>
            {
                try { await g.SyncAsync(_services.Reviews); }
                catch { }
                finally { _startup.Step(g.Title); }
            })));
            _services.Settings.LastScoreSyncUtc = DateTime.UtcNow;
            RefreshBacklogValue();
            RefreshGenreOptions();
            MetadataCompleted?.Invoke();
        }
        finally
        {
            _startup.Finish();
            IsSyncing = false;
        }
    }

    async Task LoadMetadataAsync(List<GameItemViewModel> items)
    {
        var withCovers = items.Where(i => i.EffectiveCoverUrl != null).ToList();
        // Only games never looked up go to the network; the rest are read from the cache
        // and are not counted, so the bar shows what is actually being fetched.
        var toFetch = items.Where(i => _services.Reviews.NeedsFetch(i.Item)).Select(i => i.Item).ToHashSet();
        _startup.BeginSteps("Loading artwork and scores", toFetch.Count, "to fetch");

        // Started on a worker thread on purpose. Both loaders marshal their own UI
        // updates through the dispatcher, so they are safe anywhere — but each one
        // opens with a database cache lookup that completes synchronously, and
        // kicking off two thousand of them from the UI thread ran two thousand
        // queries there before a single one actually yielded.
        await Task.Run(async () =>
        {
            // Filter on the effective cover, not the store's: a game with no store
            // art is exactly the one most likely to carry a user-chosen image, and
            // testing Item.CoverUrl here skipped precisely those.
            var coverTasks = withCovers.Select(async i =>
            {
                try { await i.LoadCoverAsync(_services.Covers); }
                catch { }
            });

            var reviewTasks = items.Select(async i =>
            {
                try { await i.LoadReviewAsync(_services.Reviews); }
                catch { }
                finally { if (toFetch.Contains(i.Item)) _startup.Step(i.Title); }
            });

            await Task.WhenAll(coverTasks.Concat(reviewTasks));

            // Last, and one at a time: an installed game that still has no cover
            // gets its exe's icon. The shell reads those on a single thread anyway.
            foreach (var i in items.Where(i => i.Installed && !i.HasCover))
            {
                try { await i.LoadIconAsync(_services.HeroArt); }
                catch { }
            }
        });

        try
        {
            // Scores finish well after the scan does, so they carry their own stamp.
            _services.Settings.LastScoreSyncUtc = DateTime.UtcNow;
            RefreshBacklogValue();
            RefreshGenreOptions();
            MetadataCompleted?.Invoke();
        }
        finally
        {
            // The last thing anyone was waiting on, so the pill goes green here —
            // and it has to go green even if the tail above threw, or the app would
            // claim to be working forever.
            _startup.Finish();
        }
    }

    /// <summary>Raised once cover art and scores have finished loading.</summary>
    public event Action? MetadataCompleted;

    void ApplyFilter()
    {
        IEnumerable<GameItemViewModel> q = _all;

        if (ActiveCollection is { } collection)
            q = q.Where(i => i.CollectionIds.Contains(collection.Id));

        // Platform Filter
        if (string.Equals(SelectedFilter, "Owned on 2+ Stores", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(item => item.Item.Sources.Skip(1).Any());
        }
        else if (!string.Equals(SelectedFilter, "All", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(SelectedFilter, "All Platforms", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(item => item.Item.Sources.Any(s => MatchesSource(s, SelectedFilter)));
        }

        // Genre Filter (from the cached store metadata)
        if (!string.Equals(SelectedGenre, "All Genres", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(item => item.StoreMeta?.Genres
                .Any(g => string.Equals(g, SelectedGenre, StringComparison.OrdinalIgnoreCase)) == true);
        }

        // Installed Filter
        if (InstalledOnly)
        {
            q = q.Where(i => i.Installed);
        }

        // Search Filter
        var search = SearchText.Trim();
        if (search.Length > 0)
        {
            q = q.Where(i => i.Title.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        // Sorting
        q = SelectedSort switch
        {
            "Title (Z → A)" => q.OrderByDescending(i => i.Title, StringComparer.OrdinalIgnoreCase),
            "Disk Size (Largest First)" => q.OrderByDescending(i => i.TotalSizeBytes).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            "Disk Size (Smallest First)" => q.OrderBy(i => i.TotalSizeBytes <= 0 ? long.MaxValue : i.TotalSizeBytes).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            "Review Score (Highest)" => q.OrderByDescending(i => i.ReviewData?.CriticScore ?? i.ReviewData?.PositivePercent ?? -1).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            // Never-launched games sort last rather than being hidden.
            "Last Played" => q.OrderByDescending(i => i.LastPlayedUtc ?? DateTime.MinValue)
                              .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            // Games no store reported a playtime for sort last in both directions:
            // "least played" should surface games you own and have not touched, not
            // games we simply know nothing about.
            "Hours Played (Most)" => q.OrderByDescending(i => i.PlaytimeMinutes ?? -1)
                                      .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            "Hours Played (Least)" => q.OrderBy(i => i.PlaytimeMinutes ?? int.MaxValue)
                                       .ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            "Platform / Store" => q.OrderBy(i => i.PrimarySourceName).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            _ => q.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
        };

        _filtered = q.ToList();
        Items.Clear();
        foreach (var i in _filtered.Take(PageSize)) Items.Add(i);
        FilterText = DescribeFilter(_filtered.Count);
    }

    /// <summary>Every active narrowing, in toolbar order, behind the count it leaves.</summary>
    string DescribeFilter(int shown)
    {
        var parts = new List<string>();
        if (ActiveCollection is { } collection) parts.Add(collection.Name);
        if (!string.Equals(SelectedFilter, "All", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(SelectedFilter, "All Platforms", StringComparison.OrdinalIgnoreCase))
            parts.Add(SelectedFilter);
        if (!string.Equals(SelectedGenre, "All Genres", StringComparison.OrdinalIgnoreCase))
            parts.Add(SelectedGenre);
        if (InstalledOnly) parts.Add("installed only");
        var search = SearchText.Trim();
        if (search.Length > 0) parts.Add($"“{search}”");

        return parts.Count == 0 ? "" : $"{shown} shown · {string.Join(" · ", parts)}";
    }

    /// <summary>
    /// Realises the next page of the filtered list. Called from the view whenever the
    /// scroll position nears the bottom — including right after a page lands that was
    /// not enough to fill the viewport, since growing the extent fires ScrollChanged
    /// again and the check re-runs until the list is ahead of the reader.
    /// </summary>
    public void LoadMore()
    {
        if (Items.Count >= _filtered.Count) return;
        for (int i = Items.Count, end = Math.Min(i + PageSize, _filtered.Count); i < end; i++)
            Items.Add(_filtered[i]);
    }

    public static bool MatchesSource(Models.GameSource source, string filter)
    {
        return filter.ToLowerInvariant() switch
        {
            "steam" => source == Models.GameSource.Steam,
            "ea" or "ea app" or "electronic arts" => source == Models.GameSource.Ea,
            "epic" or "epic games" => source == Models.GameSource.Epic,
            "gog" or "gog galaxy" => source == Models.GameSource.Gog,
            "ubisoft" or "ubisoft connect" or "uplay" => source == Models.GameSource.Ubisoft,
            "battle.net" or "battlenet" or "blizzard" => source == Models.GameSource.BattleNet,
            "xbox" or "ms store" or "windows store" or "microsoft store" or "xbox / ms store" => source == Models.GameSource.WindowsStore,
            "custom" or "local" => source == Models.GameSource.Custom,
            _ => source.DisplayName().Equals(filter, StringComparison.OrdinalIgnoreCase)
        };
    }

    public void LaunchSelected() => Launch(Selected);

    /// <summary>
    /// Starts a game and records it. The game is a parameter because a right-click
    /// does not move the selection — running the selected game from another game's
    /// context menu would launch the wrong one, and log the wrong one too.
    /// </summary>
    public void Launch(GameItemViewModel? game) => TryLaunch(game);

    /// <summary><see cref="Launch"/>, saying whether the game actually started.</summary>
    public bool TryLaunch(GameItemViewModel? game)
    {
        game ??= Selected;
        var entry = game?.LaunchEntry;
        if (game == null || entry == null) return false;
        try
        {
            Launcher.Launch(entry, game.LaunchOptions);
            _services.PlayHistory.Record(game.Title, entry.Key);
            // Time the session by watching the game's own process; only games with a
            // known install folder can be measured — see SessionTracker.
            _services.Sessions.Watch(game.Title, game.InstallDirectory, entry.Key);
            // Stamp the game in place as well as the log, so the sidebar reorders and
            // the Last Played sort is right without waiting for a rescan.
            game.LastPlayedUtc = DateTime.UtcNow;
            RefreshRecentlyPlayed();
            Status = $"Launched '{entry.Title}' via {Models.GameSourceInfo.DisplayName(entry.Source)}.";
            return true;
        }
        catch (Exception ex)
        {
            // Only a launch that actually started counts as played.
            Status = "Launch failed: " + ex.Message;
            return false;
        }
    }

    // ---- big picture ----

    Views.BigPictureWindow? _bigPicture;

    /// <summary>
    /// Opens the full-screen, console-style home screen over the monitor Cogas is
    /// on. A second request while it is up just brings it forward.
    /// </summary>
    public void OpenBigPicture()
    {
        if (_bigPicture != null)
        {
            _bigPicture.Activate();
            return;
        }
        var owner = (Avalonia.Application.Current?.ApplicationLifetime
            as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner == null) return;

        var content = new Views.BigPictureContent(
            Playable: BigPictureOrder(_all),
            NotInstalled: _all.Where(g => !g.Installed && g.CanInstall).ToList(),
            Collections: Collections.Select(c => (c.Id, c.Name)).ToList(),
            // Start on the game the library has open, so switching views keeps your place.
            Selected: Selected,
            LibraryEmpty: _all.Count == 0);
        var window = new Views.BigPictureWindow(owner, content, this, _services);
        window.Closed += (_, _) => _bigPicture = null;
        _bigPicture = window;
        window.Show(owner);
    }

    /// <summary>
    /// What Big Picture shows: every game that can be started, most recently played
    /// first — whether Cogas or the store saw that play — then alphabetically, so the
    /// game you are most likely to want is the one already in focus.
    /// </summary>
    public static List<GameItemViewModel> BigPictureOrder(IEnumerable<GameItemViewModel> games) =>
        BigPictureSort.Recent.Apply(games.Where(g => g.CanLaunch));

    /// <summary>Hands an owned game to its store to install. True if the store was asked.</summary>
    public bool TryInstall(GameItemViewModel game)
    {
        if (game.InstallUri is not { } uri) return false;
        try
        {
            Launcher.OpenUrl(uri);
            Status = $"Asked {BigPictureShelf.InstallStoreOf(game).DisplayName()} to install '{game.Title}'.";
            return true;
        }
        catch (Exception ex)
        {
            Status = "Install failed: " + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Store page, description, tags and achievements for one game — what the
    /// details drawer fetches when a game is opened, for Big Picture's details panel.
    /// </summary>
    public Task LoadDetailsAsync(GameItemViewModel game) => Task.WhenAll(
        LoadAchievementsFor(game), LoadSteamPageFor(game));

    async Task AddGameAsync()
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime
            as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner == null) return;
        var game = await new Views.AddGameWindow().ShowDialog<Models.CustomGame?>(owner);
        if (game == null) return;

        // The picked image goes into the database now, so the game keeps its cover
        // however the original file fares later.
        string? warning = null;
        if (game.CoverPath != null)
        {
            try { game.CoverPath = _services.CoverArt.Store(game.CoverPath); }
            catch (Exception ex)
            {
                warning = $"Added '{game.Title}' without its cover: {ex.Message}";
                game.CoverPath = null;
            }
        }

        _services.Db.CustomAdd(game);
        await RescanAsync();
        if (warning != null) Status = warning;
    }

    // ---- collection editing ----

    GameItemViewModel? _pendingCollectionGame;

    bool _showNewCollection;
    public bool ShowNewCollection
    {
        get => _showNewCollection;
        private set => this.RaiseAndSetIfChanged(ref _showNewCollection, value);
    }

    string _newCollectionName = "";
    public string NewCollectionName
    {
        get => _newCollectionName;
        set => this.RaiseAndSetIfChanged(ref _newCollectionName, value);
    }

    void ConfirmNewCollection()
    {
        try
        {
            var created = _services.Collections.Create(NewCollectionName);
            if (_pendingCollectionGame is { } game)
                _services.Collections.Add(created.Id, game.Title);

            ShowNewCollection = false;
            _pendingCollectionGame = null;
            ReloadCollections();
            Status = $"Collection '{created.Name}' created.";
        }
        catch (Exception ex)
        {
            Status = ex.Message;
        }
    }

    /// <summary>True when Steam is installed locally and its categories can be read.</summary>
    public bool CanImportSteamCategories => SteamCategoryFiles().Count > 0;

    /// <summary>Both generations of category file, for every signed-in account.</summary>
    List<string> SteamCategoryFiles()
    {
        var steam = _services.Providers.OfType<Providers.SteamProvider>().FirstOrDefault();
        var root = steam?.InstallRoot();
        return root == null ? new List<string>() : Providers.SteamCategories.CollectionFiles(root);
    }

    /// <summary>
    /// Pulls Steam's own categories in as collections. One-way on purpose — see
    /// SteamCategories for why writing back is not safe.
    /// </summary>
    void ImportSteamCategories()
    {
        try
        {
            var files = SteamCategoryFiles();
            if (files.Count == 0)
            {
                Status = "Steam is not installed here, so there are no categories to import.";
                return;
            }

            // Several signed-in accounts each have their own files, and a current
            // install has the classic tags file and the cloud collections file side by
            // side (the former usually empty now); merge everything by name.
            var merged = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in files)
            {
                foreach (var (name, appIds) in Providers.SteamCategories.Parse(file, File.ReadAllText(file)))
                {
                    if (!merged.TryGetValue(name, out var list)) merged[name] = list = new List<string>();
                    foreach (var id in appIds)
                        if (!list.Contains(id, StringComparer.Ordinal)) list.Add(id);
                }
            }

            if (merged.Count == 0)
            {
                Status = "Steam has no categories set up on this machine.";
                return;
            }

            var steamGames = _all
                .SelectMany(g => g.Item.Entries)
                .Where(e => e.Source == GameSource.Steam)
                .Select(e => (e.SourceId, e.Title))
                .ToList();

            // The import reports only what it newly filed, so a count of zero no
            // longer tells two very different situations apart: none of these games
            // are in the library, or all of them were imported already. How much of
            // what Steam files the library actually holds separates them.
            var scanned = steamGames.Select(g => g.SourceId).ToHashSet(StringComparer.Ordinal);
            var matched = merged.Values
                .SelectMany(ids => ids)
                .Distinct(StringComparer.Ordinal)
                .Count(scanned.Contains);

            var added = _services.Collections.ImportSteamCategories(merged, steamGames);
            ReloadCollections();
            Status = matched == 0
                ? "No Steam categories matched games in your library."
                : added == 0
                    ? "Your Steam categories were already up to date here."
                    : $"Imported {merged.Count} Steam " +
                      $"{(merged.Count == 1 ? "category" : "categories")} · {added} added.";
        }
        catch (Exception ex)
        {
            Status = $"Could not read Steam's categories: {ex.Message}";
        }
    }

    // ---- renaming and deleting a collection ----

    // The row whichever prompt is open refers to, remembered from the right-click until
    // the prompt is answered. The prompt reads its name and count, so the row has to
    // outlive the menu that opened it.
    CollectionViewModel? _collectionUnderEdit;

    bool _showRenameCollection;
    public bool ShowRenameCollection
    {
        get => _showRenameCollection;
        private set => this.RaiseAndSetIfChanged(ref _showRenameCollection, value);
    }

    string _renameCollectionName = "";
    public string RenameCollectionName
    {
        get => _renameCollectionName;
        set => this.RaiseAndSetIfChanged(ref _renameCollectionName, value);
    }

    bool _showDeleteCollection;
    public bool ShowDeleteCollection
    {
        get => _showDeleteCollection;
        private set => this.RaiseAndSetIfChanged(ref _showDeleteCollection, value);
    }

    string _deleteCollectionTitle = "";
    /// <summary>Headline of the delete prompt, naming the collection.</summary>
    public string DeleteCollectionTitle
    {
        get => _deleteCollectionTitle;
        private set => this.RaiseAndSetIfChanged(ref _deleteCollectionTitle, value);
    }

    string _deleteCollectionDetail = "";
    /// <summary>The reassuring half: what a delete does and does not touch.</summary>
    public string DeleteCollectionDetail
    {
        get => _deleteCollectionDetail;
        private set => this.RaiseAndSetIfChanged(ref _deleteCollectionDetail, value);
    }

    void AskRenameCollection(CollectionViewModel? c)
    {
        if (c == null) return;
        _collectionUnderEdit = c;
        RenameCollectionName = c.Name;
        ShowRenameCollection = true;
    }

    void ConfirmRenameCollection()
    {
        if (_collectionUnderEdit is not { } c) { ShowRenameCollection = false; return; }
        try
        {
            var was = c.Name;
            _services.Collections.Rename(c.Id, RenameCollectionName);
            ShowRenameCollection = false;
            _collectionUnderEdit = null;
            ReloadCollections();
            Status = $"Collection '{was}' renamed to '{RenameCollectionName.Trim()}'.";
        }
        catch (Exception ex)
        {
            // Same as the new-collection prompt: an empty name leaves the prompt open
            // with the complaint in the status bar, rather than losing what was typed.
            Status = ex.Message;
        }
    }

    void AskDeleteCollection(CollectionViewModel? c)
    {
        if (c == null) return;
        _collectionUnderEdit = c;
        DeleteCollectionTitle = $"Delete “{c.Name}”?";
        DeleteCollectionDetail = c.Count switch
        {
            0 => "The collection is empty, so nothing else changes.",
            1 => "This removes the collection and the one game in it. "
                 + "The game itself stays in your library.",
            _ => $"This removes the collection and the {c.Count} games in it. "
                 + "The games themselves stay in your library.",
        };
        ShowDeleteCollection = true;
    }

    void ConfirmDeleteCollection()
    {
        if (_collectionUnderEdit is not { } c) { ShowDeleteCollection = false; return; }
        if (ActiveCollection?.Id == c.Id) ActiveCollection = null;
        _services.Collections.Delete(c.Id);
        ShowDeleteCollection = false;
        _collectionUnderEdit = null;
        ReloadCollections();
        Status = $"Collection '{c.Name}' deleted. The games themselves are untouched.";
    }

    /// <summary>Adds or removes the game depending on whether it is already a member.</summary>
    public void ToggleCollection(GameItemViewModel? game, CollectionViewModel? collection)
    {
        if (game == null || collection == null) return;
        if (game.CollectionIds.Contains(collection.Id))
        {
            _services.Collections.Remove(collection.Id, game.Title);
            Status = $"Removed '{game.Title}' from {collection.Name}.";
        }
        else
        {
            _services.Collections.Add(collection.Id, game.Title);
            Status = $"Added '{game.Title}' to {collection.Name}.";
        }
        ReloadCollections();
    }

    async Task SetCoverAsync(GameItemViewModel? sel)
    {
        if (sel == null) return;

        var owner = (Avalonia.Application.Current?.ApplicationLifetime
            as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner == null) return;

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Choose cover art for {sel.Title}",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Images")
                {
                    Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif" },
                },
            },
        });
        if (files.Count == 0) return;

        var source = files[0].TryGetLocalPath();
        if (source == null)
        {
            Status = "That image is not on the local filesystem — copy it to disk first.";
            return;
        }

        try
        {
            sel.CustomCover = _services.CoverArt.Set(sel.Title, source);
            await sel.ReloadCoverAsync(_services.Covers);
            Status = $"Cover art updated for '{sel.Title}'.";
        }
        catch (Exception ex)
        {
            Status = "Could not set the cover: " + ex.Message;
        }
    }

    /// <summary>
    /// Opens the Launch Options dialog for the entry this game would actually start
    /// from, and saves whatever comes back. The game is a parameter for the same
    /// reason the cover commands take one: a right-click does not move the selection.
    /// </summary>
    async Task EditLaunchOptionsAsync(GameItemViewModel? game)
    {
        game ??= Selected;
        if (game?.LaunchEntry is not { } entry)
        {
            Status = "Launch options need an installed copy of the game.";
            return;
        }

        var owner = (Avalonia.Application.Current?.ApplicationLifetime
            as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner == null) return;

        var dialog = new Views.LaunchOptionsWindow(entry, game.LaunchOptions);
        var result = await dialog.ShowDialog<Models.LaunchOptions?>(owner);
        if (result == null) return;   // cancelled; Reset closes with LaunchOptions.None

        try
        {
            _services.LaunchOptions.Set(entry, result);
            game.LaunchOptions = _services.LaunchOptions.For(entry);
            Status = game.HasLaunchOptions
                ? $"Launch options saved for '{game.Title}'."
                : $"Launch options for '{game.Title}' reset to the platform default.";
        }
        catch (Exception ex)
        {
            Status = "Could not save the launch options: " + ex.Message;
        }
    }

    void ClearLaunchOptions(GameItemViewModel? game)
    {
        game ??= Selected;
        if (game?.LaunchEntry is not { } entry || !game.HasLaunchOptions) return;
        try
        {
            _services.LaunchOptions.Set(entry, Models.LaunchOptions.None);
            game.LaunchOptions = Models.LaunchOptions.None;
            Status = $"Launch options for '{game.Title}' reset to the platform default.";
        }
        catch (Exception ex)
        {
            Status = "Could not reset the launch options: " + ex.Message;
        }
    }

    async Task ClearCoverAsync(GameItemViewModel? sel)
    {
        if (sel is not { HasCustomCover: true }) return;
        try
        {
            _services.CoverArt.Clear(sel.Title);
            sel.CustomCover = null;
            await sel.ReloadCoverAsync(_services.Covers);
            Status = $"Cover art for '{sel.Title}' reset to the store artwork.";
        }
        catch (Exception ex)
        {
            Status = "Could not reset the cover: " + ex.Message;
        }
    }

    async Task RemoveCustomAsync()
    {
        if (Selected is not { IsCustom: true } sel) return;
        _services.Db.CustomRemove(long.Parse(sel.Item.Entries[0].SourceId));
        Selected = null;
        await RescanAsync();
    }
}
