using System.Reactive;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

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

    public ReactiveCommand<Unit, Unit> OpenStoreClientCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenStoreBrowserCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenFolderCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenSteamDbCommand { get; }

    public GameItemViewModel(LibraryItem item)
    {
        Item = item;
        Initials = MakeInitials(item.Title);
        
        var primarySource = item.Entries.Count > 0 ? item.Entries[0].Source : GameSource.Custom;
        var baseColor = Color.Parse(primarySource.TileColor());
        var darkColor = Color.FromArgb(255, (byte)(baseColor.R * 0.35), (byte)(baseColor.G * 0.35), (byte)(baseColor.B * 0.35));
        
        TileBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.7, 1.0, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(baseColor, 0.0),
                new GradientStop(darkColor, 1.0)
            }
        };
        DotBrushes = item.Sources
            .Select(s => new SolidColorBrush(Color.Parse(s.DotColor())))
            .ToList();
        EntryLines = item.Entries.Select(e => new GameEntryLineViewModel(e)).ToList();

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
    }

    public string Title => Item.Title;
    public bool Installed => Item.Installed;
    public string StateText => Installed ? "Installed" : "Owned · not installed";
    public string Badges => string.Join("  ·  ", Item.Sources.Select(s => s.DisplayName()));
    public string PrimarySourceName => Item.Sources.Any() ? Item.Sources.First().DisplayName() : "Custom";
    public IBrush PrimarySourceBrush => DotBrushes.Count > 0 ? DotBrushes[0] : new SolidColorBrush(Color.Parse("#15803D"));
    public string Subtitle => Installed ? (string.IsNullOrEmpty(SizeText) ? "Ready to play" : SizeText) : "Cloud library";
    public string Initials { get; }
    public IBrush TileBrush { get; }
    public List<SolidColorBrush> DotBrushes { get; }
    public List<GameEntryLineViewModel> EntryLines { get; }
    public bool CanLaunch => Item.Launchable != null;
    public bool IsCustom => Item.Entries.Count == 1 && Item.Entries[0].Source == GameSource.Custom;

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
        }
    }

    public bool HasCover => Cover != null;

    string? _customCoverPath;
    /// <summary>A user-chosen image, which takes precedence over the store's art.</summary>
    public string? CustomCoverPath
    {
        get => _customCoverPath;
        set
        {
            this.RaiseAndSetIfChanged(ref _customCoverPath, value);
            this.RaisePropertyChanged(nameof(HasCustomCover));
        }
    }

    public bool HasCustomCover => !string.IsNullOrEmpty(CustomCoverPath);

    /// <summary>Ids of the collections this game belongs to, as of the last scan.</summary>
    public HashSet<long> CollectionIds { get; } = new();

    DateTime? _lastPlayedUtc;
    /// <summary>When Cogas last launched this game; null if it never has.</summary>
    public DateTime? LastPlayedUtc
    {
        get => _lastPlayedUtc;
        set
        {
            this.RaiseAndSetIfChanged(ref _lastPlayedUtc, value);
            this.RaisePropertyChanged(nameof(HasBeenPlayed));
            this.RaisePropertyChanged(nameof(LastPlayedText));
        }
    }

    int _launchCount;
    /// <summary>How many times Cogas has launched this game.</summary>
    public int LaunchCount
    {
        get => _launchCount;
        set
        {
            this.RaiseAndSetIfChanged(ref _launchCount, value);
            this.RaisePropertyChanged(nameof(LastPlayedText));
        }
    }

    public bool HasBeenPlayed => LastPlayedUtc != null;

    /// <summary>
    /// Null rather than empty when the game has never been launched — an empty string
    /// still renders an empty tooltip box.
    /// </summary>
    public string? LastPlayedText
    {
        get
        {
            if (LastPlayedUtc is not { } t) return null;
            var when = $"Played {RelativeTime.Describe(t)}";
            return LaunchCount > 1 ? $"{when} · {LaunchCount} launches" : when;
        }
    }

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
    public string? EffectiveCoverUrl => CustomCoverPath ?? Item.CoverUrl;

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

    public async Task LoadReviewAsync(ReviewService reviews)
    {
        if (_reviewData != null) return;
        var data = await reviews.GetReviewAsync(Item).ConfigureAwait(false);
        if (data != null)
            await Dispatcher.UIThread.InvokeAsync(() => ReviewData = data);
    }

    static string MakeInitials(string title)
    {
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var chars = words.Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray();
        return chars.Length > 0 ? new string(chars) : "?";
    }
}
