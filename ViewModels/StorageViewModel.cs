using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using Avalonia.Media;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One drive that holds games: how full it is, and how much of that is games.</summary>
public sealed class DriveRowViewModel : ViewModelBase
{
    public string Drive { get; }
    public string Label { get; }
    public long Total { get; }
    public long Free { get; }
    public long Games { get; }
    public int Count { get; }

    public DriveRowViewModel(string drive, string label, long total, long free, long games, int count)
    {
        Drive = drive;
        Label = label;
        Total = total;
        Free = free;
        Games = games;
        Count = count;
    }

    public bool HasCapacity => Total > 0;
    /// <summary>Everything on the drive that is not one of these games.</summary>
    public long Other => Math.Max(0, Total - Free - Games);
    public double GamesFraction => Total > 0 ? (double)Games / Total : 0;
    public double OtherFraction => Total > 0 ? (double)Other / Total : 0;

    public string GamesText => StorageReport.Size(Games);
    public string OtherText => StorageReport.Size(Other);
    public string FreeText => StorageReport.Size(Free);
    public string TotalText => StorageReport.Size(Total);
    public string CountText => Count == 1 ? "1 game" : $"{Count} games";
    public string ShareText => Total > 0 ? $"{GamesFraction:P0} of the drive is games" : "Drive not reachable right now";
    public string CapacityText => Total > 0 ? $"{ShareText}  ·  {TotalText} in all" : ShareText;

    bool _isSelected;
    public bool IsSelected { get => _isSelected; set => this.RaiseAndSetIfChanged(ref _isSelected, value); }
}

/// <summary>One store's share of the game storage.</summary>
public sealed class StoreRowViewModel : ViewModelBase
{
    public GameSource Store { get; }
    public string Name => Store.DisplayName();
    public IBrush DotBrush { get; }
    public long Bytes { get; }
    public int Count { get; }
    public double Share { get; }
    /// <summary>Against the biggest store, so the bars use the whole width.</summary>
    public double Fraction { get; }

    public StoreRowViewModel(StoreFootprint footprint, long largest)
    {
        Store = footprint.Store;
        DotBrush = new SolidColorBrush(Color.Parse(footprint.Store.DotColor()));
        Bytes = footprint.Bytes;
        Count = footprint.Count;
        Share = footprint.Share;
        Fraction = largest > 0 ? (double)footprint.Bytes / largest : 0;
    }

    public string SizeText => StorageReport.Size(Bytes);
    public string CountText => Count == 1 ? "1 game" : $"{Count} games";
    public string ShareText => Share.ToString("P0", CultureInfo.CurrentCulture);

    bool _isSelected;
    public bool IsSelected { get => _isSelected; set => this.RaiseAndSetIfChanged(ref _isSelected, value); }
}

/// <summary>One installed game on the Storage page.</summary>
public sealed class SizeRowViewModel : ViewModelBase
{
    public GameItemViewModel Game { get; }
    public GameSource Store { get; }
    public string StoreName => Store.DisplayName();
    public string? Drive { get; }
    public string? Folder { get; }

    public SizeRowViewModel(GameItemViewModel game, GameSource store, string? drive, string? folder)
    {
        Game = game;
        Store = store;
        Drive = drive;
        Folder = folder;
    }

    long _bytes;
    public long Bytes
    {
        get => _bytes;
        set
        {
            this.RaiseAndSetIfChanged(ref _bytes, value);
            this.RaisePropertyChanged(nameof(SizeText));
        }
    }

    bool _measuring;
    /// <summary>Its folder is still being added up.</summary>
    public bool Measuring
    {
        get => _measuring;
        set
        {
            this.RaiseAndSetIfChanged(ref _measuring, value);
            this.RaisePropertyChanged(nameof(SizeText));
        }
    }

    /// <summary>Where the number came from: the store, or Cogas adding up the folder.</summary>
    public bool Measured { get; set; }

    double _fraction;
    public double Fraction { get => _fraction; set => this.RaiseAndSetIfChanged(ref _fraction, value); }

    public string SizeText => Measuring ? "measuring…" : Bytes > 0 ? StorageReport.Size(Bytes) : "—";
    public string WhereText => Drive is { } d ? $"{StoreName}  ·  {d}" : StoreName;
    public string SourceTooltip => Measured
        ? "Measured by Cogas, by adding up the install folder."
        : $"As {StoreName} reports it.";

    public bool CanOpenFolder => Game.HasInstallDir;
    public bool CanUninstall => Game.CanUninstall;
}

/// <summary>The games on one drive, as a section of the list.</summary>
public sealed class DriveGroupViewModel
{
    public string Title { get; }
    public string Detail { get; }
    public List<SizeRowViewModel> Games { get; }

    public DriveGroupViewModel(string title, string detail, List<SizeRowViewModel> games)
    {
        Title = title;
        Detail = detail;
        Games = games;
    }
}

/// <summary>
/// The Storage page: how much room the installed games take, drive by drive,
/// store by store and game by game. Opening it reads what is already known — the
/// sizes stores report and folder measurements cached from before — and then
/// measures the folders it still has no number for, one at a time in the
/// background, filling the page in as each one finishes.
/// </summary>
public sealed class StorageViewModel : ViewModelBase
{
    readonly LibraryViewModel _library;
    readonly AppServices _services;
    readonly Action<GameItemViewModel> _showInLibrary;
    List<SizeRowViewModel> _all = new();
    CancellationTokenSource? _measuring;

    public ObservableCollection<DriveRowViewModel> Drives { get; } = new();
    public ObservableCollection<StoreRowViewModel> Stores { get; } = new();
    /// <summary>The game list, a section per drive.</summary>
    public ObservableCollection<DriveGroupViewModel> Groups { get; } = new();

    public ReactiveCommand<Unit, Unit> RemeasureCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearFilterCommand { get; }
    public ReactiveCommand<DriveRowViewModel, Unit> FilterDriveCommand { get; }
    public ReactiveCommand<StoreRowViewModel, Unit> FilterStoreCommand { get; }
    public ReactiveCommand<SizeRowViewModel, Unit> OpenFolderCommand { get; }
    public ReactiveCommand<SizeRowViewModel, Unit> ShowInLibraryCommand { get; }
    public ReactiveCommand<SizeRowViewModel, Unit> UninstallCommand { get; }

    public StorageViewModel(LibraryViewModel library, AppServices services, Action<GameItemViewModel> showInLibrary)
    {
        _library = library;
        _services = services;
        _showInLibrary = showInLibrary;

        RemeasureCommand = ReactiveCommand.Create(() => Refresh(remeasure: true));
        ClearFilterCommand = ReactiveCommand.Create(() =>
        {
            _driveFilter = null;
            _storeFilter = null;
            ApplyFilter();
        });
        FilterDriveCommand = ReactiveCommand.Create<DriveRowViewModel>(d =>
        {
            _driveFilter = _driveFilter == d.Drive ? null : d.Drive;
            ApplyFilter();
        });
        FilterStoreCommand = ReactiveCommand.Create<StoreRowViewModel>(s =>
        {
            _storeFilter = _storeFilter == s.Store ? null : s.Store;
            ApplyFilter();
        });
        OpenFolderCommand = ReactiveCommand.Create<SizeRowViewModel>(r =>
        {
            if (r.Folder != null) Launcher.OpenFolder(r.Folder);
        });
        ShowInLibraryCommand = ReactiveCommand.Create<SizeRowViewModel>(r => _showInLibrary(r.Game));
        UninstallCommand = ReactiveCommand.Create<SizeRowViewModel>(r =>
        {
            // The platform owns the uninstall and asks before it does anything.
            if (r.Game.UninstallUri is { } u) Launcher.OpenUrl(u);
        });
    }

    // ---- the headline ----

    string _totalText = "";
    public string TotalText { get => _totalText; private set => this.RaiseAndSetIfChanged(ref _totalText, value); }

    string _summaryText = "";
    public string SummaryText { get => _summaryText; private set => this.RaiseAndSetIfChanged(ref _summaryText, value); }

    string _progressText = "";
    public string ProgressText { get => _progressText; private set => this.RaiseAndSetIfChanged(ref _progressText, value); }

    bool _isMeasuring;
    public bool IsMeasuring { get => _isMeasuring; private set => this.RaiseAndSetIfChanged(ref _isMeasuring, value); }

    public bool HasGames => _all.Count > 0;

    // ---- filter ----

    string? _driveFilter;
    GameSource? _storeFilter;

    public bool HasFilter => _driveFilter != null || _storeFilter != null;

    public string FilterText => (_storeFilter, _driveFilter) switch
    {
        ({ } s, { } d) => $"{s.DisplayName()} on {d}",
        ({ } s, null) => s.DisplayName(),
        (null, { } d) => $"On {d}",
        _ => "",
    };

    string _gamesHeader = "GAMES";
    public string GamesHeader { get => _gamesHeader; private set => this.RaiseAndSetIfChanged(ref _gamesHeader, value); }

    void ApplyFilter()
    {
        var shown = _all
            .Where(r => _driveFilter == null || string.Equals(r.Drive, _driveFilter, StringComparison.OrdinalIgnoreCase))
            .Where(r => _storeFilter == null || r.Store == _storeFilter)
            .OrderByDescending(r => r.Bytes)
            .ThenBy(r => r.Game.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        // Bars against the largest game shown, so a filtered list still fills its width.
        long largest = shown.Count > 0 ? shown.Max(r => r.Bytes) : 0;
        foreach (var r in shown) r.Fraction = largest > 0 ? (double)r.Bytes / largest : 0;

        // A section per drive, in the same order as the drive cards; games the
        // page could not place on a drive last.
        Groups.Clear();
        foreach (var group in shown
                     .GroupBy(r => r.Drive ?? "", StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => g.Key.Length == 0)
                     .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var games = group.ToList();
            var drive = Drives.FirstOrDefault(d => string.Equals(d.Drive, group.Key, StringComparison.OrdinalIgnoreCase));
            var title = group.Key.Length == 0 ? "Somewhere else"
                : drive is { Label.Length: > 0 } ? $"{group.Key}  {drive.Label}" : group.Key;
            var detail = $"{StorageReport.Size(games.Sum(r => r.Bytes))}  ·  {(games.Count == 1 ? "1 game" : $"{games.Count} games")}";
            Groups.Add(new DriveGroupViewModel(title, detail, games));
        }

        foreach (var d in Drives) d.IsSelected = d.Drive == _driveFilter;
        foreach (var s in Stores) s.IsSelected = s.Store == _storeFilter;

        long bytes = shown.Sum(r => r.Bytes);
        GamesHeader = HasFilter
            ? $"GAMES  ·  {FilterText.ToUpperInvariant()}  ·  {StorageReport.Size(bytes)}"
            : "GAMES";
        this.RaisePropertyChanged(nameof(HasFilter));
        this.RaisePropertyChanged(nameof(FilterText));
    }

    // ---- building it ----

    /// <summary>
    /// Rebuilt each time the page opens, from the last scan. With
    /// <paramref name="remeasure"/>, every folder Cogas measured is measured again
    /// rather than read from the cache.
    /// </summary>
    public void Refresh(bool remeasure = false)
    {
        _measuring?.Cancel();
        var cts = _measuring = new CancellationTokenSource();

        var rows = new List<SizeRowViewModel>();
        var toMeasure = new List<SizeRowViewModel>();
        foreach (var game in _library.AllGames.Where(g => g.Installed))
        {
            var entry = game.Item.Entries.FirstOrDefault(e => e.Installed) ?? game.Item.Entries[0];
            var folder = game.InstallDirectory;
            var row = new SizeRowViewModel(game, entry.Source, StorageReport.DriveOf(folder), folder);

            if (game.StoreSizeBytes is { } reported)
            {
                row.Bytes = reported;
            }
            else if (folder != null && Directory.Exists(folder))
            {
                row.Measured = true;
                var cached = remeasure ? null : _services.Sizes.Cached(folder);
                if (cached is { } c)
                {
                    row.Bytes = c;
                    game.SetMeasuredSize(c);
                }
                else
                {
                    row.Measuring = true;
                    toMeasure.Add(row);
                }
            }
            rows.Add(row);
        }
        _all = rows;
        this.RaisePropertyChanged(nameof(HasGames));
        Recount();

        if (toMeasure.Count > 0) _ = MeasureAsync(toMeasure, cts.Token);
        else
        {
            IsMeasuring = false;
            ProgressText = "";
        }
    }

    /// <summary>The folders still without a size, one at a time; the page fills in as each finishes.</summary>
    async Task MeasureAsync(List<SizeRowViewModel> rows, CancellationToken ct)
    {
        IsMeasuring = true;
        int done = 0;
        foreach (var row in rows)
        {
            if (ct.IsCancellationRequested) return;
            ProgressText = $"Measuring {done + 1} of {rows.Count}: {row.Game.Title}";
            long bytes;
            try { bytes = await _services.Sizes.MeasureAsync(row.Folder!, ct); }
            catch (OperationCanceledException) { return; }
            catch { bytes = 0; }
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                row.Bytes = bytes;
                row.Measuring = false;
                if (bytes > 0) row.Game.SetMeasuredSize(bytes);
                Recount();
            });
            done++;
        }
        IsMeasuring = false;
        ProgressText = "";
    }

    /// <summary>Totals, drives and stores from the rows as they stand, then the list.</summary>
    void Recount()
    {
        var footprints = _all
            .Select(r => new GameFootprint(r.Game.Title, r.Store, r.Drive, r.Bytes))
            .ToList();
        long total = footprints.Sum(f => f.Bytes);
        TotalText = StorageReport.Size(total);
        int known = _all.Count(r => r.Bytes > 0);
        SummaryText = _all.Count == known
            ? $"{_all.Count} installed {(_all.Count == 1 ? "game" : "games")}"
            : $"{known} of {_all.Count} installed games sized";

        Stores.Clear();
        var stores = StorageReport.ByStore(footprints);
        long largestStore = stores.Count > 0 ? stores[0].Bytes : 0;
        foreach (var s in stores) Stores.Add(new StoreRowViewModel(s, largestStore));

        Drives.Clear();
        foreach (var d in StorageReport.ByDrive(footprints)) Drives.Add(DriveRow(d));

        ApplyFilter();
    }

    static DriveRowViewModel DriveRow(DriveFootprint d)
    {
        long total = 0, free = 0;
        string label = "";
        try
        {
            var info = new DriveInfo(d.Drive.Length == 2 ? d.Drive + "\\" : d.Drive);
            if (info.IsReady)
            {
                total = info.TotalSize;
                free = info.AvailableFreeSpace;
                label = string.IsNullOrWhiteSpace(info.VolumeLabel) ? Kind(info.DriveType) : info.VolumeLabel;
            }
        }
        catch
        {
            // A disconnected drive or an unreachable share: show the games, not the capacity.
        }
        return new DriveRowViewModel(d.Drive, label, total, free, d.Bytes, d.Count);
    }

    static string Kind(DriveType type) => type switch
    {
        DriveType.Removable => "Removable drive",
        DriveType.Network => "Network drive",
        _ => "Local disk",
    };
}
