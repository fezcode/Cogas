using System.Reactive;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One achievement row: what it is, and how many people have it.</summary>
public sealed class AchievementLineViewModel
{
    public string Name { get; }
    public string Description { get; }
    public bool HasDescription => Description.Length > 0;

    /// <summary>e.g. "2.3% of players" — empty when Steam gave no global figure.</summary>
    public string RarityText { get; }
    public bool HasRarity => RarityText.Length > 0;

    /// <summary>Under 5% is genuinely uncommon and worth colouring.</summary>
    public bool IsRare { get; }

    public AchievementLineViewModel(SteamAchievement a)
    {
        Name = a.DisplayName;
        Description = a.Description ?? "";
        RarityText = a.GlobalPercent is { } p ? $"{p:0.#}% of players" : "";
        IsRare = a.GlobalPercent is < 5;
    }
}

/// <summary>One platform chip in the hero: opens that platform's store page.</summary>
public sealed class GameEntryLineViewModel
{
    public string SourceName { get; }
    public string Text { get; }
    public string Tooltip { get; }
    public bool HasStorePage { get; }
    public bool HasClientStorePage { get; }
    public bool HasSteamDb { get; }
    public ReactiveCommand<Unit, Unit> OpenSteamDbCommand { get; }
    public SolidColorBrush DotBrush { get; }
    public bool Installed { get; }
    public string? InstallDir { get; }
    public bool HasInstallDir => !string.IsNullOrEmpty(InstallDir) && (Directory.Exists(InstallDir) || File.Exists(InstallDir));
    public string StatusBadgeText => Installed ? "Installed" : "Cloud Library";
    public ReactiveCommand<Unit, Unit> OpenStoreCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenClientStoreCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenFolderCommand { get; }

    public GameEntryLineViewModel(GameEntry entry)
    {
        SourceName = entry.Source.DisplayName();
        Installed = entry.Installed;
        InstallDir = entry.InstallDir;
        Text = $"{SourceName} — {(entry.Installed ? "Installed" : "Owned, not installed")}" +
               (entry.InstallDir != null ? $" ({entry.InstallDir})" : "");
        DotBrush = new SolidColorBrush(Color.Parse(entry.Source.DotColor()));
        Tooltip = $"{SourceName} — {(entry.Installed ? "installed" : "owned, not installed")}" +
                  (entry.InstallDir != null ? $"\n{entry.InstallDir}" : "") +
                  (StoreLinks.For(entry) != null ? "\nClick to open the store page" : "");
        var url = StoreLinks.For(entry);
        var clientUri = StoreLinks.ClientFor(entry);
        var steamDb = StoreLinks.SteamDbFor(entry);
        HasStorePage = url != null;
        HasClientStorePage = clientUri != null;
        HasSteamDb = steamDb != null;
        OpenSteamDbCommand = ReactiveCommand.Create(() =>
        {
            if (steamDb != null) Launcher.OpenUrl(steamDb);
        });
        OpenStoreCommand = ReactiveCommand.Create(() =>
        {
            if (url != null) Launcher.OpenUrl(url);
        });
        OpenClientStoreCommand = ReactiveCommand.Create(() =>
        {
            if (clientUri != null) Launcher.OpenUrl(clientUri);
        });
        OpenFolderCommand = ReactiveCommand.Create(() =>
        {
            if (entry.InstallDir != null) Launcher.OpenFolder(entry.InstallDir);
        });
    }
}

public sealed class GameItemViewModel : ViewModelBase
{
    public LibraryItem Item { get; }

    public bool HasInstallDir => !string.IsNullOrEmpty(InstallDirectory) && (Directory.Exists(InstallDirectory) || File.Exists(InstallDirectory));
    public string? InstallDirectory => Item.Entries.Select(e => e.InstallDir).FirstOrDefault(d => !string.IsNullOrEmpty(d));
    public bool HasStoreClient => !string.IsNullOrEmpty(ClientStoreUri);
    public string? ClientStoreUri => Item.Entries.Select(StoreLinks.ClientFor).FirstOrDefault(u => u != null);
    public string? WebStoreUri => Item.Entries.Select(StoreLinks.For).FirstOrDefault(u => u != null);
    public bool HasStorePage => WebStoreUri != null || ClientStoreUri != null;

    /// <summary>SteamDB for whichever of this game's entries is the Steam one.</summary>
    public string? SteamDbUri => Item.Entries.Select(StoreLinks.SteamDbFor).FirstOrDefault(u => u != null);
    public bool HasSteamDb => SteamDbUri != null;

    // ---- install / uninstall ----
    //
    // Offered from the entry that is not on disk (install) or the one that is
    // (uninstall), so a game owned on Steam and installed from GOG still offers the
    // Steam install rather than nothing.

    public string? InstallUri => Item.Entries
        .Where(e => !e.Installed)
        .Select(StoreLinks.InstallUriFor)
        .FirstOrDefault(u => u != null);

    public string? UninstallUri => Item.Entries
        .Where(e => e.Installed)
        .Select(StoreLinks.UninstallUriFor)
        .FirstOrDefault(u => u != null);

    /// <summary>Owned somewhere that can install it, and not already on disk there.</summary>
    public bool CanInstall => InstallUri != null;

    public bool CanUninstall => UninstallUri != null;

    public ReactiveCommand<Unit, Unit> OpenStoreClientCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenStoreBrowserCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenFolderCommand { get; }
public ReactiveCommand<Unit, Unit> OpenSteamDbCommand { get; }

    /// <summary>Hands the request to the platform; Steam owns the dialog that follows.</summary>
    public ReactiveCommand<Unit, Unit> InstallCommand { get; }
    public ReactiveCommand<Unit, Unit> UninstallCommand { get; }

    public GameItemViewModel(LibraryItem item)
    {
        Item = item;
        Initials = MakeInitials(item.Title);

        OpenStoreClientCommand = ReactiveCommand.Create(() =>
        {
            if (ClientStoreUri != null) Launcher.OpenUrl(ClientStoreUri);
        });
        OpenStoreBrowserCommand = ReactiveCommand.Create(() =>
        {
            if (WebStoreUri != null) Launcher.OpenUrl(WebStoreUri);
        });
        OpenFolderCommand = ReactiveCommand.Create(() =>
        {
            if (InstallDirectory != null) Launcher.OpenFolder(InstallDirectory);
        });
        OpenCriticPageCommand = ReactiveCommand.Create(() =>
        {
            if (ReviewData?.CriticUrl is { } u) Launcher.OpenUrl(u);
        });
        OpenSteamDbCommand = ReactiveCommand.Create(() =>
        {
            if (SteamDbUri is { } u) Launcher.OpenUrl(u);
        });
        InstallCommand = ReactiveCommand.Create(() =>
        {
            if (InstallUri is { } u) Launcher.OpenUrl(u);
        });
        UninstallCommand = ReactiveCommand.Create(() =>
        {
            if (UninstallUri is { } u) Launcher.OpenUrl(u);
        });
    }

    public string Title => Item.Title;
    public bool Installed => Item.Installed;
    public string StateText => Installed ? "Installed" : "Owned · not installed";
    public string Badges => string.Join("  ·  ", Item.Sources.Select(s => s.DisplayName()));
    public string PrimarySourceName => Item.Sources.Any() ? Item.Sources.First().DisplayName() : "Custom";
    public IBrush PrimarySourceBrush => DotBrushes.Count > 0 ? DotBrushes[0] : new SolidColorBrush(Color.Parse("#15803D"));

    /// <summary>Ink for text sitting on the platform color: most identity colors are
    /// bright and want dark ink, but a deep one (Xbox green) needs light ink.</summary>
    public IBrush PrimarySourceInk
    {
        get
        {
            var c = (PrimarySourceBrush as SolidColorBrush)?.Color ?? Colors.White;
            var brightness = (c.R * 299 + c.G * 587 + c.B * 114) / 1000;
            return new SolidColorBrush(Color.Parse(brightness > 128 ? "#0E1A14" : "#F5F9F7"));
        }
    }
    public string Subtitle => Installed ? (string.IsNullOrEmpty(SizeText) ? "Ready to play" : SizeText) : "Cloud library";
    public string Initials { get; }

    // Brushes and entry lines are built on first read rather than in the
    // constructor, for two reasons. Avalonia brushes derive from Animatable, which
    // refuses to be constructed off the UI thread, and the library is now built on
    // a worker thread. And they are pure decoration: of a thousand games the grid
    // draws a screenful at a time, and the entry lines belong to the one selected
    // game, so building them all up front cost thousands of allocations that were
    // never drawn. Every reader is a binding, so every read is on the UI thread.

    IBrush? _tileBrush;
    /// <summary>The platform-colored gradient behind a game with no cover art.</summary>
    public IBrush TileBrush => _tileBrush ??= BuildTileBrush();

    IBrush BuildTileBrush()
    {
        var primarySource = Item.Entries.Count > 0 ? Item.Entries[0].Source : GameSource.Custom;
        var baseColor = Color.Parse(primarySource.TileColor());
        var darkColor = Color.FromArgb(
            255, (byte)(baseColor.R * 0.35), (byte)(baseColor.G * 0.35), (byte)(baseColor.B * 0.35));

        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.7, 1.0, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(baseColor, 0.0),
                new GradientStop(darkColor, 1.0)
            }
        };
    }

    List<SolidColorBrush>? _dotBrushes;
    /// <summary>One dot per storefront the game was found on.</summary>
    public List<SolidColorBrush> DotBrushes => _dotBrushes ??= Item.Sources
        .Select(s => new SolidColorBrush(Color.Parse(s.DotColor())))
        .ToList();

    List<GameEntryLineViewModel>? _entryLines;
    /// <summary>One line per storefront entry, for the details pane.</summary>
    public List<GameEntryLineViewModel> EntryLines =>
        _entryLines ??= Item.Entries.Select(e => new GameEntryLineViewModel(e)).ToList();

    public bool IsCustom => Item.Entries.Count == 1 && Item.Entries[0].Source == GameSource.Custom;

    // ---- launch parameters ----

    /// <summary>
    /// The entry a launch actually goes through. Falls back to any installed entry so
    /// a platform that reported no launch route can still be given one by choosing an
    /// executable in the Launch Options dialog.
    /// </summary>
    public GameEntry? LaunchEntry => Item.Launchable ?? Item.Entries.FirstOrDefault(e => e.Installed);

    /// <summary>A chosen executable is a launch route of its own, so it counts.</summary>
    public bool CanLaunch => Item.Launchable != null ||
                             (LaunchOptions.ExePath != null && LaunchEntry != null);

    LaunchOptions _launchOptions = LaunchOptions.None;
    /// <summary>Set by the library after each scan, and again whenever the dialog saves.</summary>
    public LaunchOptions LaunchOptions
    {
        get => _launchOptions;
        set
        {
            this.RaiseAndSetIfChanged(ref _launchOptions, value);
            foreach (var p in new[]
            {
                nameof(CanLaunch), nameof(HasLaunchOptions), nameof(LaunchArgsText),
                nameof(HasLaunchArgs), nameof(LaunchExeName), nameof(HasLaunchExe),
                nameof(LaunchRouteText),
            })
                this.RaisePropertyChanged(p);
        }
    }

    public bool HasLaunchOptions => !LaunchOptions.IsEmpty;

    /// <summary>Only what the user set — the platform's own arguments are not theirs to read.</summary>
    public string LaunchArgsText => LaunchOptions.Args ?? "";

    public bool HasLaunchArgs => LaunchArgsText.Length > 0;

    /// <summary>Just the file name; the full path is the tooltip's job.</summary>
    public string LaunchExeName => LaunchOptions.ExePath is { } p ? Path.GetFileName(p) : "";

    public bool HasLaunchExe => LaunchExeName.Length > 0;

    /// <summary>One line saying what will actually start, so the route is never a surprise.</summary>
    public string LaunchRouteText
    {
        get
        {
            var entry = LaunchEntry;
            if (entry == null) return "Not installed";
            if (LaunchOptions.ExePath != null) return $"Runs {LaunchExeName} directly";
            if (!HasLaunchArgs) return $"Starts through {entry.Source.DisplayName()}";
            return LaunchPlan.ArgsNeedExecutable(entry)
                ? $"{entry.Source.DisplayName()} takes no parameters — choose an executable"
                : $"Parameters passed through {entry.Source.DisplayName()}";
        }
    }

    long? _computedSizeBytes;
    public long TotalSizeBytes
    {
        get
        {
            if (_computedSizeBytes.HasValue) return _computedSizeBytes.Value;

            var bytes = Item.Entries.Select(e => e.SizeBytes).FirstOrDefault(b => b != null);
            if (bytes != null && bytes.Value > 0)
            {
                _computedSizeBytes = bytes.Value;
                return bytes.Value;
            }

            var dir = InstallDirectory;
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                try
                {
                    var dInfo = new DirectoryInfo(dir);
                    long total = 0;
                    foreach (var file in dInfo.EnumerateFiles("*", SearchOption.AllDirectories))
                    {
                        total += file.Length;
                    }
                    _computedSizeBytes = total;
                    return total;
                }
                catch { }
            }

            _computedSizeBytes = 0;
            return 0;
        }
    }

    /// <summary>
    /// What a game's store reported for its size, or null when it reported none and
    /// the folder has to be measured instead.
    /// </summary>
    public long? StoreSizeBytes => Item.Entries
        .Where(e => e.Installed)
        .Select(e => e.SizeBytes)
        .FirstOrDefault(b => b is > 0);

    /// <summary>
    /// A size measured off the UI thread (see <see cref="GameSizeService"/>). Once
    /// set, <see cref="TotalSizeBytes"/> uses it instead of walking the folder itself.
    /// </summary>
    public void SetMeasuredSize(long bytes)
    {
        _computedSizeBytes = bytes;
        this.RaisePropertyChanged(nameof(TotalSizeBytes));
        this.RaisePropertyChanged(nameof(SizeText));
        this.RaisePropertyChanged(nameof(Subtitle));
    }

    public string SizeText
    {
        get
        {
            var bytes = TotalSizeBytes;
            if (bytes <= 0) return "";
            if (bytes >= 1073741824)
                return $"{bytes / 1073741824.0:0.0} GB on disk";
            return $"{bytes / 1048576.0:0.0} MB on disk";
        }
    }

    Bitmap? _cover;
    public Bitmap? Cover
    {
        get => _cover;
        private set
        {
            this.RaiseAndSetIfChanged(ref _cover, value);
            this.RaisePropertyChanged(nameof(HasCover));
            this.RaisePropertyChanged(nameof(ShowIcon));
        }
    }

    public bool HasCover => Cover != null;

    // ---- exe icon ----
    //
    // Some stores publish no art at all (Battle.net, EA, a hand-added exe), and a
    // Ubisoft game only has what Ubisoft never shares. Their exe's own icon is the
    // one picture that is truly theirs, so a game with no cover wears that instead
    // of initials, on a ground of the icon's own colour.

    Bitmap? _icon;
    public Bitmap? Icon
    {
        get => _icon;
        private set
        {
            this.RaiseAndSetIfChanged(ref _icon, value);
            this.RaisePropertyChanged(nameof(HasIcon));
            this.RaisePropertyChanged(nameof(ShowIcon));
            this.RaisePropertyChanged(nameof(ShowInitials));
        }
    }

    public bool HasIcon => Icon != null;

    /// <summary>The icon stands in only where there is no cover.</summary>
    public bool ShowIcon => HasIcon && !HasCover;

    /// <summary>Initials are the last resort: no cover and no icon.</summary>
    public bool ShowInitials => !HasIcon;

    /// <summary>Only for an installed game still without a cover once covers have loaded.</summary>
    public async Task LoadIconAsync(HeroArtService art)
    {
        if (_icon != null || _cover != null || !Installed) return;
        var icon = await art.IconAsync(this).ConfigureAwait(false);
        if (icon == null) return;
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            _tileBrush = icon.Ground();
            this.RaisePropertyChanged(nameof(TileBrush));
            Icon = icon.Image;
        });
    }

    string? _customCover;
    /// <summary>A user-chosen image — a <see cref="CoverRef"/> into the database —
    /// which takes precedence over the store's art.</summary>
    public string? CustomCover
    {
        get => _customCover;
        set
        {
            this.RaiseAndSetIfChanged(ref _customCover, value);
            this.RaisePropertyChanged(nameof(HasCustomCover));
        }
    }

    public bool HasCustomCover => !string.IsNullOrEmpty(CustomCover);

    /// <summary>Ids of the collections this game belongs to, as of the last scan.</summary>
    public HashSet<long> CollectionIds { get; } = new();

    DateTime? _lastPlayedUtc;
    /// <summary>When Cogas last launched this game; null if it never has. Drives the
    /// Last Played sort and the order of the sidebar's recently-played list.</summary>
    public DateTime? LastPlayedUtc
    {
        get => _lastPlayedUtc;
        set
        {
            this.RaiseAndSetIfChanged(ref _lastPlayedUtc, value);
            this.RaisePropertyChanged(nameof(HasBeenPlayed));
        }
    }

    public bool HasBeenPlayed => LastPlayedUtc != null;

    // ---- Cogas-measured playtime ----
    //
    // A third figure, kept apart from both of the above: sessions Cogas itself timed
    // by watching the game's process. It only counts launches made from Cogas, but it
    // works on every store — including the ones that report no playtime at all.

    (int Minutes, int Sessions) _tracked;
    /// <summary>Set from the sessions table after each scan.</summary>
    public (int Minutes, int Sessions) Tracked
    {
        get => _tracked;
        set
        {
            this.RaiseAndSetIfChanged(ref _tracked, value);
            this.RaisePropertyChanged(nameof(HasTrackedTime));
            this.RaisePropertyChanged(nameof(TrackedText));
            this.RaisePropertyChanged(nameof(TrackedTooltip));
        }
    }

    public bool HasTrackedTime => Tracked.Minutes > 0;

    /// <summary>e.g. "3.5 h in Cogas".</summary>
    public string TrackedText => HasTrackedTime ? $"{Playtime.Text(Tracked.Minutes)} in Cogas" : "";

    public string TrackedTooltip => HasTrackedTime
        ? $"Measured by Cogas across {Tracked.Sessions} {(Tracked.Sessions == 1 ? "session" : "sessions")} it launched and timed itself.\n" +
          "Counts every store, but only launches made from Cogas."
        : "";

    // ---- store-reported playtime ----
    //
    // Kept apart from LastPlayedUtc above on purpose. That one spans every platform but
    // only counts launches Cogas performed; these come from the storefront and count
    // every session, but only on the store that reported them. Merging the two would
    // make a heavily played GOG game look untouched next to a Steam one.

    /// <summary>Minutes the store reports, or null if no store reported any.</summary>
    public int? PlaytimeMinutes => Item.PlaytimeMinutes;

    /// <summary>"47 h", "45 min", "Never played", or empty when no store said.</summary>
    public string PlaytimeText => Playtime.Text(PlaytimeMinutes);

    /// <summary>Tile-corner form: empty rather than "Never played".</summary>
    public string PlaytimeBadge => Playtime.Badge(PlaytimeMinutes);

    /// <summary>True when a store gave us a playtime at all, zero included.</summary>
    public bool HasPlaytime => Item.HasStorePlaytime;

    /// <summary>True only when there is a non-zero figure worth putting on a tile.</summary>
    public bool HasPlaytimeBadge => PlaytimeMinutes is > 0;

    /// <summary>Owned, reported by a store, and never started there.</summary>
    public bool IsUnplayed => Item.HasStorePlaytime && PlaytimeMinutes is <= 0;

    public DateTime? StoreLastPlayedUtc => Item.StoreLastPlayedUtc;

    public bool HasStoreLastPlayed => Item.StoreLastPlayedUtc != null;

    /// <summary>Which store the playtime came from, so the number is never anonymous.</summary>
    public string PlaytimeSourceName => Item.Entries
        .Where(e => e.PlaytimeMinutes != null)
        .OrderByDescending(e => e.PlaytimeMinutes)
        .Select(e => e.Source.DisplayName())
        .FirstOrDefault() ?? "";

    public string PlaytimeTooltip => HasPlaytime
        ? $"{PlaytimeSourceName} reports {Playtime.Text(PlaytimeMinutes).ToLowerInvariant()}" +
          (HasStoreLastPlayed
              ? Environment.NewLine + $"Last played there {RelativeTime.Describe(StoreLastPlayedUtc)}"
              : "")
        : "";

    /// <summary>
    /// Toggles this game in a collection. It lives on the game rather than the library
    /// so a context menu can pass the collection as its parameter while the game comes
    /// from the menu's own data context — a menu item can only carry one parameter.
    /// </summary>
    public ReactiveCommand<CollectionViewModel, Unit>? ToggleCollectionCommand { get; set; }

    public bool IsInCollection(CollectionViewModel c) => CollectionIds.Contains(c.Id);

    public void RaiseCollectionsChanged() => this.RaisePropertyChanged(nameof(CollectionNames));

    /// <summary>Set by the library so the drawer can list membership without a lookup.</summary>
    public Func<IEnumerable<string>>? CollectionNameLookup { get; set; }

    public IEnumerable<string> CollectionNames => CollectionNameLookup?.Invoke() ?? Enumerable.Empty<string>();

    /// <summary>What to actually draw: the override if there is one, else the store's art.</summary>
    public string? EffectiveCoverUrl => CustomCover ?? Item.CoverUrl;

    public async Task LoadCoverAsync(CoverCache cache)
    {
        if (_cover != null || EffectiveCoverUrl == null) return;
        var bmp = await cache.GetAsync(EffectiveCoverUrl).ConfigureAwait(false);
        if (bmp != null)
            await Dispatcher.UIThread.InvokeAsync(() => Cover = bmp);
    }

    /// <summary>Reloads the tile after the cover changed, so the grid updates immediately.</summary>
    public async Task ReloadCoverAsync(CoverCache cache)
    {
        var url = EffectiveCoverUrl;
        var bmp = url == null ? null : await cache.GetAsync(url).ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(() => Cover = bmp);
    }

    GameReviewData? _reviewData;
    public GameReviewData? ReviewData
    {
        get => _reviewData;
        private set
        {
            this.RaiseAndSetIfChanged(ref _reviewData, value);
            foreach (var p in new[]
            {
                nameof(HasReview), nameof(HasCriticScore), nameof(CriticScoreText),
                nameof(CriticSourceText), nameof(CriticScoreBrush), nameof(CriticTooltipText),
                nameof(HasCriticPage),
                nameof(HasPlayerScore), nameof(PlayerScoreText), nameof(PlayerScoreBrush),
                nameof(ReviewBadgeText), nameof(ReviewTooltipText), nameof(ReviewScoreBrush),
                nameof(ReviewDetailText),
            })
                this.RaisePropertyChanged(p);
        }
    }

    // ---- achievements ----

    AchievementSummary? _achievements;
    public AchievementSummary? Achievements
    {
        get => _achievements;
        private set
        {
            this.RaiseAndSetIfChanged(ref _achievements, value);
            foreach (var p in new[]
            {
                nameof(HasAchievements), nameof(AchievementText), nameof(AchievementPercent),
                nameof(AchievementPercentText), nameof(RarestUnlocked), nameof(HasRarestUnlocked),
            })
                this.RaisePropertyChanged(p);
        }
    }

    public bool HasAchievements => Achievements?.Any == true;

    public string AchievementText => Achievements is { Any: true } a ? $"{a.Unlocked} of {a.Total}" : "";

    /// <summary>0-100, for the progress bar.</summary>
    public double AchievementPercent => Achievements?.Percent ?? 0;

    public string AchievementPercentText => Achievements is { Any: true } a ? $"{a.Percent}%" : "";

    /// <summary>The five rarest unlocked, which are the ones worth showing off.</summary>
    public IReadOnlyList<AchievementLineViewModel> RarestUnlocked => Achievements is { Any: true } a
        ? a.RarestUnlocked.Take(5).Select(x => new AchievementLineViewModel(x)).ToList()
        : Array.Empty<AchievementLineViewModel>();

    public bool HasRarestUnlocked => RarestUnlocked.Count > 0;

    /// <summary>Fetched only when a game is actually opened — see AchievementService.</summary>
    public async Task LoadAchievementsAsync(AchievementService achievements)
    {
        if (_achievements != null) return;
        var data = await achievements.GetAsync(Item).ConfigureAwait(false);
        if (data != null)
            await Dispatcher.UIThread.InvokeAsync(() => Achievements = data);
    }

    // ---- storefront metadata ----

    StoreMetaRow? _storeMeta;
    public StoreMetaRow? StoreMeta
    {
        get => _storeMeta;
        private set
        {
            this.RaiseAndSetIfChanged(ref _storeMeta, value);
            foreach (var p in new[]
            {
                nameof(HasPrice), nameof(PriceText), nameof(IsDiscounted), nameof(DiscountText),
                nameof(HasGenres), nameof(GenresText), nameof(HasReleaseDate), nameof(ReleaseDateText),
            })
                this.RaisePropertyChanged(p);
        }
    }

    public bool HasPrice => StoreMeta?.Price != null || StoreMeta?.IsFree == true;

    public string PriceText => StoreMeta is { } m
        ? Money.Format(m.Price, m.Currency, m.IsFree)
        : "";

    public bool IsDiscounted => StoreMeta?.DiscountPercent > 0;

    public string DiscountText => IsDiscounted ? $"-{StoreMeta!.DiscountPercent}%" : "";

    public bool HasGenres => StoreMeta?.Genres.Count > 0;

    public string GenresText => StoreMeta?.Genres is { Count: > 0 } g ? string.Join(" · ", g) : "";

    public bool HasReleaseDate => !string.IsNullOrEmpty(StoreMeta?.ReleaseDate);

    public string ReleaseDateText => StoreMeta?.ReleaseDate ?? "";

    public bool HasReview => ReviewData != null &&
        (ReviewData.CriticScore != null || ReviewData.PositivePercent != null || ReviewData.ReviewDesc != null);

    // ---- critic score (Metacritic via Steam, or RAWG) ----

    public bool HasCriticScore => ReviewData?.CriticScore != null;

    public string CriticScoreText => ReviewData?.CriticScore is { } c ? c.ToString() : "";

    public string CriticSourceText => ReviewData?.CriticSource ?? "Critics";

    public string CriticTooltipText => ReviewData?.CriticScore is { } c
        ? $"{ReviewData.CriticSource ?? "Critic"} score: {c}/100 — {ScoreWord(c)}\nClick to open the review page"
        : "";

    public bool HasCriticPage => !string.IsNullOrEmpty(ReviewData?.CriticUrl);

    public IBrush CriticScoreBrush => ScoreBrush(ReviewData?.CriticScore);

    // ---- player score (Steam user reviews) ----

    public bool HasPlayerScore => ReviewData?.PositivePercent != null || ReviewData?.ReviewDesc != null;

    public string PlayerScoreText => ReviewData switch
    {
        { PositivePercent: { } p, ReviewDesc: { } d } => $"{d} · {p}%",
        { PositivePercent: { } p } => $"{p}% positive",
        { ReviewDesc: { } d } => d,
        _ => "",
    };

    public IBrush PlayerScoreBrush => ScoreBrush(ReviewData?.PositivePercent);

    // ---- compact badge shown on the cover tiles ----

    public string ReviewBadgeText => ReviewData switch
    {
        { CriticScore: { } c } => c.ToString(),
        { PositivePercent: { } p } => $"{p}%",
        _ => "",
    };

    public string ReviewTooltipText => ReviewData switch
    {
        { CriticScore: { } c } => $"{ReviewData.CriticSource ?? "Critic"} {c}/100" +
                                  (ReviewData.ReviewDesc is { } d ? $"\nPlayers: {d}" : ""),
        { ReviewDesc: { } d, PositivePercent: { } p } => $"Players: {d} ({p}% positive)",
        { ReviewDesc: { } d } => $"Players: {d}",
        _ => "",
    };

    public string ReviewDetailText => ReviewData switch
    {
        { CriticScore: { } c, ReviewDesc: { } d } => $"{c} critics · {d}",
        { CriticScore: { } c } => $"{c} critics",
        { ReviewDesc: { } d, PositivePercent: { } p } => $"{d} ({p}%)",
        { ReviewDesc: { } d } => d,
        _ => "",
    };

    /// <summary>Tile badge follows the critic score when there is one, else the player score.</summary>
    public IBrush ReviewScoreBrush => ScoreBrush(ReviewData?.CriticScore ?? ReviewData?.PositivePercent);

    public ReactiveCommand<Unit, Unit> OpenCriticPageCommand { get; }

    static IBrush ScoreBrush(int? score) => new SolidColorBrush(Color.Parse(score switch
    {
        >= 75 => "#22C55E",
        >= 50 => "#F59E0B",
        not null => "#EF4444",
        _ => "#22C55E",
    }));

    static string ScoreWord(int score) => score switch
    {
        >= 90 => "universal acclaim",
        >= 75 => "generally favorable",
        >= 50 => "mixed",
        _ => "unfavorable",
    };

    // ---- Steam store page ----
    //
    // Same discipline as achievements: the appdetails endpoint throttles hard, so the
    // page is fetched when a Steam game is actually opened in the drawer, never during
    // the scan. SteamStore caches it in SQLite, so reopening a game costs nothing.

    /// <summary>The numeric Steam appid, when one of this game's entries is a real
    /// Steam app. A title-derived id would fetch the wrong game's page.</summary>
    public string? SteamAppId => Item.Entries
        .Where(e => e.Source == GameSource.Steam &&
                    e.SourceId.Length > 0 && e.SourceId.All(char.IsAsciiDigit))
        .Select(e => e.SourceId)
        .FirstOrDefault();

    SteamAppDetails? _steamPage;
    public SteamAppDetails? SteamPage
    {
        get => _steamPage;
        private set
        {
            this.RaiseAndSetIfChanged(ref _steamPage, value);
            foreach (var p in new[]
            {
                nameof(HasSteamDetails), nameof(SteamDescription), nameof(HasSteamDescription),
                nameof(SteamDevelopersText), nameof(HasSteamDevelopers),
                nameof(SteamPublishersText), nameof(HasSteamPublishers),
                nameof(SteamCategoriesText), nameof(HasSteamCategories),
            })
                this.RaisePropertyChanged(p);
        }
    }

    public bool HasSteamDetails => SteamPage != null;

    public string SteamDescription => SteamPage?.ShortDescription ?? "";

    public bool HasSteamDescription => SteamDescription.Length > 0;

    public string SteamDevelopersText => SteamPage is { Developers.Count: > 0 } p
        ? string.Join(", ", p.Developers)
        : "";

    public bool HasSteamDevelopers => SteamDevelopersText.Length > 0;

    /// <summary>Empty when the publisher is the developer — "Valve / Valve" says nothing.</summary>
    public string SteamPublishersText => SteamPage is { Publishers.Count: > 0 } p &&
                                         !p.Publishers.SequenceEqual(p.Developers)
        ? string.Join(", ", p.Publishers)
        : "";

    public bool HasSteamPublishers => SteamPublishersText.Length > 0;

    /// <summary>e.g. "Single-player · Steam Achievements · Full controller support".</summary>
    public string SteamCategoriesText => SteamPage is { Categories.Count: > 0 } p
        ? string.Join(" · ", p.Categories)
        : "";

    public bool HasSteamCategories => SteamCategoriesText.Length > 0;

    /// <summary>Fetched only when a Steam game is opened — see the note above.</summary>
    public async Task LoadSteamPageAsync(SteamStore store)
    {
        if (_steamPage != null || SteamAppId is not { } appId) return;
        var page = await store.PageAsync(appId).ConfigureAwait(false);
        if (page != null && page != SteamAppDetails.Empty)
            await Dispatcher.UIThread.InvokeAsync(() => SteamPage = page);
    }

    // ---- Steam user tags ----
    //
    // Separate fetch from the page: appdetails does not carry the user tags, only
    // genres and categories. Same on-open discipline, and SteamStore caches per app.

    IReadOnlyList<string> _steamTags = Array.Empty<string>();
    /// <summary>"Roguelike", "Souls-like"… — clicking one browses the tag in the store.</summary>
    public IReadOnlyList<string> SteamTags
    {
        get => _steamTags;
        private set
        {
            this.RaiseAndSetIfChanged(ref _steamTags, value);
            this.RaisePropertyChanged(nameof(HasSteamTags));
        }
    }

    public bool HasSteamTags => SteamTags.Count > 0;

    bool _steamTagsRequested;

    public async Task LoadSteamTagsAsync(SteamStore store)
    {
        if (_steamTagsRequested || SteamAppId is not { } appId) return;
        _steamTagsRequested = true;
        var tags = await store.AppTagNamesAsync(appId).ConfigureAwait(false);
        if (tags.Count > 0)
            await Dispatcher.UIThread.InvokeAsync(() => SteamTags = tags);
    }

    public Task LoadReviewAsync(ReviewService reviews) => LoadReviewAsync(reviews, force: false);

    /// <summary>Fetches the scores, price and genres again, even though they were looked up before.</summary>
    public Task SyncAsync(ReviewService reviews) => LoadReviewAsync(reviews, force: true);

    async Task LoadReviewAsync(ReviewService reviews, bool force)
    {
        if (_reviewData != null && !force) return;
        var data = await reviews.GetReviewAsync(Item, force).ConfigureAwait(false);
        // The review lookup fills the store-meta cache as a side effect of the one
        // appdetails request, so read it back afterwards rather than fetching again.
        var meta = reviews.StoreMetaFor(Item);
        if (data != null || meta != null)
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (data != null) ReviewData = data;
                if (meta != null) StoreMeta = meta;
            });
    }

    static string MakeInitials(string title)
    {
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var chars = words.Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray();
        return chars.Length > 0 ? new string(chars) : "?";
    }
}
