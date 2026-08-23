using System.Collections.ObjectModel;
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
    List<GameItemViewModel> _all = new();

    /// <summary>Raised after every scan with the per-platform game counts.</summary>
    public event Action<Dictionary<Models.GameSource, int>>? ScanCompleted;

    /// <summary>Games in the library after the last scan, before any filtering.</summary>
    public int TotalGames => _all.Count;

    public ObservableCollection<GameItemViewModel> Items { get; } = new();

    public List<string> Filters { get; } = new()
    {
        "All Platforms", "Steam", "Xbox", "EA App", "Epic Games", "GOG", "Ubisoft", "Battle.net", "Custom",
    };

    public List<string> SortOptions { get; } = new()
    {
        "Title (A → Z)",
        "Title (Z → A)",
        "Disk Size (Largest First)",
        "Disk Size (Smallest First)",
        "Review Score (Highest)",
        // No "Installed First": every entry a provider reports is installed, so the
        // key is constant unless an account sync has added owned-but-missing games,
        // and the "Installed only" checkbox covers that case better anyway.
        "Platform / Store",
    };

    string _searchText = "";
    public string SearchText { get => _searchText; set => this.RaiseAndSetIfChanged(ref _searchText, value); }

    string _selectedFilter = "All Platforms";
    public string SelectedFilter { get => _selectedFilter; set => this.RaiseAndSetIfChanged(ref _selectedFilter, value); }

    string _selectedSort = "Title (A → Z)";
    public string SelectedSort { get => _selectedSort; set => this.RaiseAndSetIfChanged(ref _selectedSort, value); }

    bool _installedOnly;
    public bool InstalledOnly { get => _installedOnly; set => this.RaiseAndSetIfChanged(ref _installedOnly, value); }

    string _status = "";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    string _viewMode = "Grid";
    public string ViewMode
    {
        get => _viewMode;
        set
        {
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
    public GameItemViewModel? Selected { get => _selected; set => this.RaiseAndSetIfChanged(ref _selected, value); }

    bool _busy;
    public bool Busy { get => _busy; private set => this.RaiseAndSetIfChanged(ref _busy, value); }

    public ReactiveCommand<Unit, Unit> RescanCommand { get; }
    public ReactiveCommand<Unit, Unit> AddGameCommand { get; }
    public ReactiveCommand<Unit, Unit> LaunchCommand { get; }
    public ReactiveCommand<Unit, Unit> RemoveCustomCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseDetailsCommand { get; }
    public ReactiveCommand<string, Unit> SetViewModeCommand { get; }
    // Take the game as a parameter: a right-click does not change the selection, so
    // a context menu must act on the tile it was opened from.
    public ReactiveCommand<GameItemViewModel, Unit> SetCoverCommand { get; }
    public ReactiveCommand<GameItemViewModel, Unit> ClearCoverCommand { get; }

    public LibraryViewModel(AppServices services)
    {
        _services = services;
        RescanCommand = ReactiveCommand.CreateFromTask(RescanAsync);
        AddGameCommand = ReactiveCommand.CreateFromTask(AddGameAsync);
        LaunchCommand = ReactiveCommand.Create(LaunchSelected);
        RemoveCustomCommand = ReactiveCommand.CreateFromTask(RemoveCustomAsync);
        CloseDetailsCommand = ReactiveCommand.Create(() => { Selected = null; });
        SetViewModeCommand = ReactiveCommand.Create<string>(mode => { ViewMode = mode; });
        SetCoverCommand = ReactiveCommand.CreateFromTask<GameItemViewModel>(SetCoverAsync);
        ClearCoverCommand = ReactiveCommand.CreateFromTask<GameItemViewModel>(ClearCoverAsync);

        this.WhenAnyValue(x => x.SearchText, x => x.SelectedFilter, x => x.InstalledOnly, x => x.SelectedSort)
            .Throttle(TimeSpan.FromMilliseconds(80), RxApp.MainThreadScheduler)
            .Subscribe(_ => ApplyFilter());
    }

    public async Task RescanAsync()
    {
        if (Busy) return;
        Busy = true;
        Status = "Scanning platforms...";
        var warnings = new List<string>();
        try
        {
            var items = await _services.Library.ScanAsync(w => warnings.Add(w));
            var overrides = _services.CoverArt.All();
            _all = items.Select(i =>
            {
                var vm = new GameItemViewModel(i);
                if (overrides.TryGetValue(Models.TitleNormalizer.Normalize(i.Title), out var custom) &&
                    File.Exists(custom))
                    vm.CustomCoverPath = custom;
                return vm;
            }).ToList();
            ApplyFilter();
            var installed = items.Count(i => i.Installed);
            Status = $"{items.Count} games · {installed} installed"
                     + (warnings.Count > 0 ? " · " + string.Join(" · ", warnings) : "");

            _services.Settings.LastLibraryScanUtc = DateTime.UtcNow;

            ScanCompleted?.Invoke(items
                .SelectMany(i => i.Sources)
                .GroupBy(s => s)
                .ToDictionary(g => g.Key, g => g.Count()));

            _ = LoadMetadataAsync(_all);
        }
        catch (Exception ex)
        {
            Status = "Scan failed: " + ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    async Task LoadMetadataAsync(List<GameItemViewModel> items)
    {
        // Filter on the effective cover, not the store's: a game with no store art
        // is exactly the one most likely to carry a user-chosen image, and testing
        // Item.CoverUrl here skipped precisely those.
        var coverTasks = items.Where(i => i.EffectiveCoverUrl != null).Select(async i =>
        {
            try { await i.LoadCoverAsync(_services.Covers); }
            catch { }
        });

        var reviewTasks = items.Select(async i =>
        {
            try { await i.LoadReviewAsync(_services.Reviews); }
            catch { }
        });

        await Task.WhenAll(coverTasks.Concat(reviewTasks));

        // Scores finish well after the scan does, so they carry their own stamp.
        _services.Settings.LastScoreSyncUtc = DateTime.UtcNow;
        MetadataCompleted?.Invoke();
    }

    /// <summary>Raised once cover art and scores have finished loading.</summary>
    public event Action? MetadataCompleted;

    void ApplyFilter()
    {
        IEnumerable<GameItemViewModel> q = _all;

        // Platform Filter
        if (!string.Equals(SelectedFilter, "All", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(SelectedFilter, "All Platforms", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(item => item.Item.Sources.Any(s => MatchesSource(s, SelectedFilter)));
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
            "Platform / Store" => q.OrderBy(i => i.PrimarySourceName).ThenBy(i => i.Title, StringComparer.OrdinalIgnoreCase),
            _ => q.OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
        };

        Items.Clear();
        foreach (var i in q) Items.Add(i);
    }

    static bool MatchesSource(Models.GameSource source, string filter)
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

    public void LaunchSelected()
    {
        var entry = Selected?.Item.Launchable;
        if (entry == null) return;
        try
        {
            Launcher.Launch(entry);
            Status = $"Launched '{entry.Title}' via {Models.GameSourceInfo.DisplayName(entry.Source)}.";
        }
        catch (Exception ex)
        {
            Status = "Launch failed: " + ex.Message;
        }
    }

    async Task AddGameAsync()
    {
        var owner = (Avalonia.Application.Current?.ApplicationLifetime
            as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner == null) return;
        var game = await new Views.AddGameWindow().ShowDialog<Models.CustomGame?>(owner);
        if (game == null) return;
        _services.Db.CustomAdd(game);
        await RescanAsync();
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
            sel.CustomCoverPath = _services.CoverArt.Set(sel.Title, source);
            await sel.ReloadCoverAsync(_services.Covers);
            Status = $"Cover art updated for '{sel.Title}'.";
        }
        catch (Exception ex)
        {
            Status = "Could not set the cover: " + ex.Message;
        }
    }

    async Task ClearCoverAsync(GameItemViewModel? sel)
    {
        if (sel is not { HasCustomCover: true }) return;
        try
        {
            _services.CoverArt.Clear(sel.Title);
            sel.CustomCoverPath = null;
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
