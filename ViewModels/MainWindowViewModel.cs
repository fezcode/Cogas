using System.Collections.ObjectModel;
using System.Reactive;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class NavItem
{
    public required StreamGeometry Icon { get; init; }
    public required string Name { get; init; }
    public required ViewModelBase Vm { get; init; }
}

public sealed class MainWindowViewModel : ViewModelBase
{
    public LibraryViewModel Library { get; }
    public StoreViewModel Store { get; }
    public DealsViewModel Deals { get; }
    public WishlistViewModel Wishlist { get; }
    public SettingsViewModel Settings { get; }

    /// <summary>The native profile page behind the sidebar's player card. Not a nav
    /// item: it has exactly one way in, the card itself.</summary>
    public ProfileViewModel Profile { get; }
    public StorageViewModel Storage { get; }
    public GuidesViewModel Guides { get; }

    public List<NavItem> NavItems { get; }

    /// <summary>
    /// The store spectrum under the wordmark — Cogas's signature. One stripe per
    /// platform; hovering a stripe names it and reports what the last scan found.
    /// </summary>
    public List<PlatformSwatchViewModel> Spectrum { get; } = Enum.GetValues<GameSource>()
        .Select(s => new PlatformSwatchViewModel(s))
        .ToList();

    public string VersionText { get; }

    readonly AppServices _services;

    string _syncTooltip = "";
    /// <summary>Backs the top-bar sync pill: when games and scores last refreshed.</summary>
    public string SyncTooltip
    {
        get => _syncTooltip;
        private set => this.RaiseAndSetIfChanged(ref _syncTooltip, value);
    }

    string _syncLabel = "Ready";
    public string SyncLabel
    {
        get => _syncLabel;
        private set => this.RaiseAndSetIfChanged(ref _syncLabel, value);
    }

    bool _isSyncing = true;
    /// <summary>Turns the pill's dot amber while Cogas is working, green when idle.</summary>
    public bool IsSyncing
    {
        get => _isSyncing;
        private set => this.RaiseAndSetIfChanged(ref _isSyncing, value);
    }

    /// <summary>
    /// What Cogas is doing right now, shared with the startup overlay and the
    /// library's progress row so all three always agree.
    /// </summary>
    public StartupStatus Startup { get; }

    // The label is relative ("4 minutes ago"), so it has to be recomputed as time
    // passes — without this it froze at whatever it said when the scan finished,
    // which meant it read "just now" for the whole session.
    readonly DispatcherTimer _syncClock;

    void RefreshSyncText()
    {
        var games = _services.Settings.LastLibraryScanUtc;
        var scores = _services.Settings.LastScoreSyncUtc;

        // While anything is running the pill reports the phase; the rest of the time
        // it goes back to saying how long ago the last scan was.
        IsSyncing = Startup.IsBusy;
        // The phase only. The pill sits beside the window controls and has no room
        // for a game title; the library's own progress row carries the detail.
        SyncLabel = Startup.IsBusy
            ? Startup.Phase
            : games == null ? "Never scanned" : RelativeTime.Describe(games);

        SyncTooltip =
            $"Games synced {RelativeTime.DescribeWithExact(games, "never")}\n" +
            $"Scores synced {RelativeTime.DescribeWithExact(scores, "never")}\n\n" +
            "Scanned locally: Steam, Epic, GOG, Ubisoft, Battle.net, EA, Xbox / Microsoft Store, Custom";
    }

    NavItem _selectedNav;
    public NavItem SelectedNav
    {
        get => _selectedNav;
        set
        {
            if (_selectedNav == value || value == null) return;

            // Unsaved changes navigation guard
            if (Current == Settings && Settings.IsDirty && value.Vm != Settings)
            {
                PendingNav = value;
                ShowUnsavedPrompt = true;
                return;
            }

            this.RaiseAndSetIfChanged(ref _selectedNav, value);
            Navigate(value.Vm);
        }
    }

    ViewModelBase _current;
    public ViewModelBase Current
    {
        get => _current;
        private set => this.RaiseAndSetIfChanged(ref _current, value);
    }

    bool _showUnsavedPrompt;
    public bool ShowUnsavedPrompt
    {
        get => _showUnsavedPrompt;
        private set => this.RaiseAndSetIfChanged(ref _showUnsavedPrompt, value);
    }

    NavItem? _pendingNav;
    public NavItem? PendingNav
    {
        get => _pendingNav;
        private set => this.RaiseAndSetIfChanged(ref _pendingNav, value);
    }

    public ReactiveCommand<Unit, Unit> ConfirmSaveAndLeaveCommand { get; }
    public ReactiveCommand<Unit, Unit> ConfirmDiscardAndLeaveCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelUnsavedPromptCommand { get; }

    // ---- About panel ----

    bool _showAbout;
    public bool ShowAbout
    {
        get => _showAbout;
        private set => this.RaiseAndSetIfChanged(ref _showAbout, value);
    }

    /// <summary>Sidebar collection list, owned by the library.</summary>
    public ObservableCollection<CollectionViewModel> Collections => Library.Collections;

    /// <summary>Games Cogas has launched, newest first — launch straight from here.</summary>
    public ObservableCollection<GameItemViewModel> RecentlyPlayed => Library.RecentlyPlayed;

    bool _hasRecentlyPlayed;
    public bool HasRecentlyPlayed
    {
        get => _hasRecentlyPlayed;
        private set => this.RaiseAndSetIfChanged(ref _hasRecentlyPlayed, value);
    }

    // ---- sidebar width ----
    //
    // The sidebar is a fixed pixel column so the nav labels never reflow, but which
    // pixel is the reader's call: long collection names want more room, a small
    // screen wants less. The bounds keep it from swallowing the content canvas or
    // shrinking past the widest nav label.

    public const double SidebarDefaultWidth = 240;
    public const double SidebarMinWidth = 200;
    public const double SidebarMaxWidth = 460;

    double _sidebarWidth = SidebarDefaultWidth;
    /// <summary>Sidebar width in pixels, remembered between runs.</summary>
    public double SidebarWidth
    {
        get => _sidebarWidth;
        set
        {
            var clamped = ClampSidebar(value);
            this.RaiseAndSetIfChanged(ref _sidebarWidth, clamped);
            _services.Settings.SidebarWidth = clamped;
        }
    }

    /// <summary>A width from settings or a drag, brought inside the bounds. A stored
    /// value can predate a change to them, and a drag can hand back NaN mid-layout.</summary>
    public static double ClampSidebar(double width) =>
        double.IsFinite(width) ? Math.Clamp(width, SidebarMinWidth, SidebarMaxWidth) : SidebarDefaultWidth;

    bool _recentExpanded = true;
    public bool RecentExpanded
    {
        get => _recentExpanded;
        set
        {
            this.RaiseAndSetIfChanged(ref _recentExpanded, value);
            _services.Settings.RecentExpanded = value;
        }
    }

    public ReactiveCommand<Unit, Unit> ToggleRecentCommand { get; }

    /// <summary>Opens the game's details in the library — deliberately not a launch:
    /// one stray click on a sidebar row must never start a game.</summary>
    public ReactiveCommand<GameItemViewModel, Unit> OpenRecentCommand { get; }

    public ReactiveCommand<CollectionViewModel, Unit> OpenCollectionCommand { get; }
    public ReactiveCommand<Unit, Unit> ImportSteamCategoriesCommand { get; }

    /// <summary>Hides the import button on machines with no Steam install.</summary>
    public bool CanImportSteamCategories => Library.CanImportSteamCategories;

    // ---- Steam player card ----
    //
    // Cosmetic and entirely optional: without a configured key there is nothing to
    // fetch, and the card simply stays hidden.

    SteamPlayer? _player;
    public SteamPlayer? Player
    {
        get => _player;
        private set
        {
            this.RaiseAndSetIfChanged(ref _player, value);
            foreach (var p in new[]
            {
                nameof(HasPlayer), nameof(PlayerName), nameof(PlayerLevelText), nameof(HasPlayerLevel),
            })
                this.RaisePropertyChanged(p);
        }
    }

    Bitmap? _playerAvatar;
    public Bitmap? PlayerAvatar
    {
        get => _playerAvatar;
        private set => this.RaiseAndSetIfChanged(ref _playerAvatar, value);
    }

    public bool HasPlayer => Player != null;
    public string PlayerName => Player?.PersonaName ?? "";
    public bool HasPlayerLevel => Player?.Level != null;
    public string PlayerLevelText => Player?.Level is { } l ? l.ToString() : "";

    public ReactiveCommand<Unit, Unit> OpenPlayerProfileCommand { get; }

    async Task LoadPlayerAsync()
    {
        var key = _services.Settings.SteamApiKey;
        var id = _services.Settings.SteamId;
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(id)) return;

        try
        {
            if (!id.All(char.IsDigit))
                id = await _services.Steam.ResolveVanityAsync(key, id).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(id)) return;

            var player = await _services.Steam.GetPlayerAsync(key, id).ConfigureAwait(false);
            if (player == null) return;

            var avatar = player.AvatarUrl == null
                ? null
                : await _services.Covers.GetAsync(player.AvatarUrl).ConfigureAwait(false);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                Player = player;
                PlayerAvatar = avatar;
                Profile.SetPlayer(player, avatar);
            });
        }
        catch
        {
            // A private profile, a bad key or no network: the card stays hidden.
        }
    }
    public ReactiveCommand<Unit, Unit> NewCollectionCommand { get; }

    bool _hasCollections;
    public bool HasCollections
    {
        get => _hasCollections;
        private set => this.RaiseAndSetIfChanged(ref _hasCollections, value);
    }

    bool _collectionsExpanded = true;
    /// <summary>Collapsed state persists, so a long list stays out of the way.</summary>
    public bool CollectionsExpanded
    {
        get => _collectionsExpanded;
        set
        {
            this.RaiseAndSetIfChanged(ref _collectionsExpanded, value);
            _services.Settings.CollectionsExpanded = value;
        }
    }

    public ReactiveCommand<Unit, Unit> ToggleCollectionsCommand { get; }

    /// <summary>Clicking a spectrum stripe filters the library to that platform.</summary>
    public ReactiveCommand<PlatformSwatchViewModel, Unit> FilterByPlatformCommand { get; }

    public ReactiveCommand<Unit, Unit> OpenAboutCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseAboutCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenProjectCommand { get; }

    public List<CreditViewModel> Credits { get; } = CreditViewModel.All();

    public string AboutVersionText { get; }
    public string AboutRuntimeText { get; }

    string _librarySummary = "Scanning your platforms…";
    public string LibrarySummary
    {
        get => _librarySummary;
        private set => this.RaiseAndSetIfChanged(ref _librarySummary, value);
    }

    public MainWindowViewModel(AppServices services, StartupStatus startup)
    {
        _services = services;
        Startup = startup;
        Library = new LibraryViewModel(services, startup);
        Store = new StoreViewModel(services, GoToSettings, CheckSteamOwnership);
        Deals = new DealsViewModel(services, GoToSettings, ViewSteamApp);
        Wishlist = new WishlistViewModel(services, ViewSteamApp);
        Settings = new SettingsViewModel(services, () => Library.RescanAsync());
        Profile = new ProfileViewModel(Library);
        Storage = new StorageViewModel(Library, services, ShowInLibrary);
        // A site named for this run (a local one, say) takes the real one's place, with its own sign-in.
        if (Services.Guides.GuideSite.ParseAddress(Program.Options.GuidesSite) is { } site)
            services.GuideAccount = new Services.Guides.GuideAccount(services.Settings, new Services.Guides.GuideSite(site));
        Guides = new GuidesViewModel(services, () => Library.AllGames.Select(g => g.Item).ToList(),
            vaultForThisRun: Program.Options.GuidesVault);
        Settings.Guides = Guides;
        Library.GuideRequested += game =>
        {
            SelectedNav = NavItems.First(n => n.Vm == Guides);
            _ = Guides.StartGuideForAsync(game.Item);
        };

        Library.ScanCompleted += counts =>
        {
            foreach (var swatch in Spectrum)
                swatch.Count = counts.TryGetValue(swatch.Source, out var n) ? n : 0;

            var platforms = counts.Count(kv => kv.Value > 0);
            var games = Library.TotalGames;
            LibrarySummary = games == 0
                ? "No games found yet — try Rescan from the Library."
                : $"{games} {(games == 1 ? "game" : "games")} from " +
                  $"{platforms} {(platforms == 1 ? "platform" : "platforms")}";

            RefreshSyncText();
        };
        Library.MetadataCompleted += RefreshSyncText;
        Library.CollectionsChanged += () => HasCollections = Library.Collections.Count > 0;
        Library.RecentlyPlayedChanged += () => HasRecentlyPlayed = Library.HasRecentlyPlayed;

        _sidebarWidth = ClampSidebar(services.Settings.SidebarWidth ?? SidebarDefaultWidth);
        _recentExpanded = services.Settings.RecentExpanded;
        ToggleRecentCommand = ReactiveCommand.Create(() => { RecentExpanded = !RecentExpanded; });
        OpenRecentCommand = ReactiveCommand.Create<GameItemViewModel>(game =>
        {
            SelectedNav = NavItems.First(n => n.Vm == Library);
            Library.Selected = game;
        });

        _collectionsExpanded = services.Settings.CollectionsExpanded;
        ToggleCollectionsCommand = ReactiveCommand.Create(() =>
        {
            CollectionsExpanded = !CollectionsExpanded;
        });

        OpenCollectionCommand = ReactiveCommand.Create<CollectionViewModel>(c =>
        {
            // Clicking the collection that is already filtering clears it, so the
            // sidebar row is the way both in and out. The banner's clear button stays
            // as the discoverable route.
            Library.ActiveCollection = Library.ActiveCollection?.Id == c.Id ? null : c;
            SelectedNav = NavItems.First(n => n.Vm == Library);
        });
        NewCollectionCommand = ReactiveCommand.Create(() =>
        {
            Library.NewCollectionCommand.Execute().Subscribe();
            SelectedNav = NavItems.First(n => n.Vm == Library);
        });
        ImportSteamCategoriesCommand = ReactiveCommand.Create(() =>
        {
            Library.ImportSteamCategoriesCommand.Execute().Subscribe();
            SelectedNav = NavItems.First(n => n.Vm == Library);
        });

        FilterByPlatformCommand = ReactiveCommand.Create<PlatformSwatchViewModel>(swatch =>
        {
            Library.ActiveCollection = null;
            Library.SelectedFilter = Library.Filters
                .FirstOrDefault(f => LibraryViewModel.MatchesSource(swatch.Source, f)) ?? "All Platforms";
            SelectedNav = NavItems.First(n => n.Vm == Library);
        });

        // Vector SVG geometries (Linear/Lucide standard).
        NavItems = new List<NavItem>
        {
            new() { Icon = StreamGeometry.Parse("M4 4h6v6H4zm10 0h6v6h-6zM4 14h6v6H4zm10 0h6v6h-6z"), Name = "Library", Vm = Library },
            new() { Icon = StreamGeometry.Parse("M18 2H6c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V4c0-1.1-.9-2-2-2zM6 4h5v8l-2.5-1.5L6 12V4z"), Name = "Guides", Vm = Guides },
            new() { Icon = StreamGeometry.Parse("M20 4H4v2h16V4zm1 10v-2l-1-5H4l-1 5v2h1v6h10v-6h4v6h2v-6h1zm-9 4H6v-4h6v4z"), Name = "Store", Vm = Store },
            new() { Icon = StreamGeometry.Parse("M21.41 11.58l-9-9C12.05 2.22 11.55 2 11 2H4c-1.1 0-2 .9-2 2v7c0 .55.22 1.05.59 1.42l9 9c.36.36.86.58 1.41.58.55 0 1.05-.22 1.41-.59l7-7c.37-.36.59-.86.59-1.41 0-.55-.23-1.06-.59-1.42zM5.5 7C4.67 7 4 6.33 4 5.5S4.67 4 5.5 4 7 4.67 7 5.5 6.33 7 5.5 7z"), Name = "Deals", Vm = Deals },
            new() { Icon = StreamGeometry.Parse("M12 21.35l-1.45-1.32C5.4 15.36 2 12.28 2 8.5 2 5.42 4.42 3 7.5 3c1.74 0 3.41.81 4.5 2.09C13.09 3.81 14.76 3 16.5 3 19.58 3 22 5.42 22 8.5c0 3.78-3.4 6.86-8.55 11.54L12 21.35z"), Name = "Wishlist", Vm = Wishlist },
            new() { Icon = StreamGeometry.Parse("M2 20h20v-4H2v4zm2-3h2v2H4v-2zM2 4v4h20V4H2zm4 3H4V5h2v2zm-4 7h20v-4H2v4zm2-3h2v2H4v-2z"), Name = "Storage", Vm = Storage },
            new() { Icon = StreamGeometry.Parse("M19.14 12.94c.04-.3.06-.61.06-.94 0-.32-.02-.64-.07-.94l2.03-1.58a.49.49 0 0 0 .12-.61l-1.92-3.32a.488.488 0 0 0-.59-.22l-2.39.96c-.5-.38-1.03-.7-1.62-.94l-.36-2.54A.484.484 0 0 0 14 2h-4c-.25 0-.46.18-.49.42l-.36 2.54c-.59.24-1.13.57-1.62.94l-2.39-.96c-.22-.08-.47 0-.59.22L2.63 8.5c-.12.21-.08.47.12.61l2.03 1.58c-.05.3-.09.63-.09.94s.02.64.07.94l-2.03 1.58a.49.49 0 0 0-.12.61l1.92 3.32c.12.22.37.29.59.22l2.39-.96c.5.38 1.03.7 1.62.94l.36 2.54c.05.24.24.41.49.41h4c.25 0 .46-.18.49-.42l.36-2.54c.59-.24 1.13-.56 1.62-.94l2.39.96c.22.08.47 0 .59-.22l1.92-3.32c.12-.22.07-.47-.12-.61l-2.01-1.58zM12 15.6c-1.98 0-3.6-1.62-3.6-3.6s1.62-3.6 3.6-3.6 3.6 1.62 3.6 3.6-1.62 3.6-3.6 3.6z"), Name = "Settings", Vm = Settings },
        };
        _selectedNav = NavItems[0];
        _current = Library;

        var version = typeof(MainWindowViewModel).Assembly.GetName().Version;
        VersionText = $"v{version?.ToString(3) ?? "dev"}";
        AboutVersionText = $"Version {version?.ToString(3) ?? "dev"}";
        AboutRuntimeText = $".NET {Environment.Version.ToString(3)} · Avalonia UI";

        OpenAboutCommand = ReactiveCommand.Create(() => { ShowAbout = true; });
        CloseAboutCommand = ReactiveCommand.Create(() => { ShowAbout = false; });
        OpenProjectCommand = ReactiveCommand.Create(() =>
            Launcher.OpenUrl("https://github.com/fezcode/Cogas"));
        // The card opens Cogas's own profile page rather than the website; the page
        // keeps an "Open on Steam" button for whoever wants the real thing. Clearing
        // the nav selection is deliberate — the page belongs to the card, not the nav.
        OpenPlayerProfileCommand = ReactiveCommand.Create(() =>
        {
            Profile.Refresh();
            Current = Profile;
            this.RaiseAndSetIfChanged(ref _selectedNav, null!, nameof(SelectedNav));
        });

        // Fire and forget: the card is decoration, and nothing else waits on it.
        _ = LoadPlayerAsync();

        ConfirmSaveAndLeaveCommand = ReactiveCommand.Create(() =>
        {
            Settings.Save();
            ShowUnsavedPrompt = false;
            if (PendingNav != null)
            {
                var target = PendingNav;
                PendingNav = null;
                this.RaiseAndSetIfChanged(ref _selectedNav, target, nameof(SelectedNav));
                Navigate(target.Vm);
            }
        });

        ConfirmDiscardAndLeaveCommand = ReactiveCommand.Create(() =>
        {
            Settings.Revert();
            ShowUnsavedPrompt = false;
            if (PendingNav != null)
            {
                var target = PendingNav;
                PendingNav = null;
                this.RaiseAndSetIfChanged(ref _selectedNav, target, nameof(SelectedNav));
                Navigate(target.Vm);
            }
        });

        CancelUnsavedPromptCommand = ReactiveCommand.Create(() =>
        {
            ShowUnsavedPrompt = false;
            PendingNav = null;
            var settingsNav = NavItems.First(n => n.Vm == Settings);
            this.RaiseAndSetIfChanged(ref _selectedNav, settingsNav, nameof(SelectedNav));
        });

        // Every phase change repaints the pill. The handler arrives on the UI
        // thread: StartupStatus marshals its notifications there.
        Startup.PropertyChanged += (_, _) => RefreshSyncText();

        RefreshSyncText();
        _syncClock = new DispatcherTimer(
            TimeSpan.FromSeconds(30), DispatcherPriority.Background, (_, _) => RefreshSyncText());
        _syncClock.Start();

        // The first scan is not started here: App.BootAsync owns the launch
        // sequence and runs it once the window is up and this view model is attached.
        StartupTrace.Mark("  MainWindowViewModel ctor done");
    }

    public void GoToSettings() => SelectedNav = NavItems.First(n => n.Vm == Settings);

    void Navigate(ViewModelBase vm)
    {
        Current = vm;
        if (vm == Store) Store.OnOpened();
        if (vm == Deals)
        {
            Deals.RefreshKeyState();
            _ = Deals.EnsureLoadedAsync();
        }
        if (vm == Wishlist) Wishlist.Load();
        if (vm == Settings) Settings.RefreshStorageSummary();
        if (vm == Storage) Storage.Refresh();
    }

    /// <summary>Opens the library with this game selected, its details showing.</summary>
    void ShowInLibrary(GameItemViewModel game)
    {
        SelectedNav = NavItems.First(n => n.Vm == Library);
        Library.Selected = game;
    }

    /// <summary>
    /// What the library knows about one Steam appid — the store's buttons hang off
    /// this. Reads the live scan, so cloud-synced owned games count as owned and a
    /// game installed mid-session is right after the next rescan.
    /// </summary>
    SteamOwnership CheckSteamOwnership(string appId)
    {
        foreach (var game in Library.AllGames)
            foreach (var entry in game.Item.Entries)
                if (entry.Source == GameSource.Steam &&
                    string.Equals(entry.SourceId, appId, StringComparison.Ordinal))
                    return entry.Installed ? SteamOwnership.Installed : SteamOwnership.Owned;
        return SteamOwnership.NotOwned;
    }

    /// <summary>Jumps to one app's page on the Store's Steam tab — handed to the
    /// Deals and Wishlist tabs so their Steam rows open inside Cogas.</summary>
    void ViewSteamApp(string appId, string name)
    {
        SelectedNav = NavItems.First(n => n.Vm == Store);
        Store.ShowSteamApp(appId, name);
    }

    /// <summary>A tag clicked in the library drawer: browse that tag on the Store's
    /// Steam tab. Bound from LibraryView, which has no store of its own.</summary>
    public ReactiveCommand<string, Unit> SearchSteamTagCommand => _searchSteamTagCommand ??=
        ReactiveCommand.Create<string>(tag =>
        {
            SelectedNav = NavItems.First(n => n.Vm == Store);
            Store.ShowSteamTagSearch(tag);
        });

    ReactiveCommand<string, Unit>? _searchSteamTagCommand;
}

