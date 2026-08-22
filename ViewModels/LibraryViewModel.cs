using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Avalonia.Controls.ApplicationLifetimes;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class LibraryViewModel : ViewModelBase
{
    readonly AppServices _services;
    List<GameItemViewModel> _all = new();

    public ObservableCollection<GameItemViewModel> Items { get; } = new();

    public List<string> Filters { get; } = new()
    {
        "All", "Steam", "Epic", "GOG", "Ubisoft", "Battle.net", "EA", "Custom",
    };

    string _searchText = "";
    public string SearchText { get => _searchText; set => this.RaiseAndSetIfChanged(ref _searchText, value); }

    string _selectedFilter = "All";
    public string SelectedFilter { get => _selectedFilter; set => this.RaiseAndSetIfChanged(ref _selectedFilter, value); }

    bool _installedOnly;
    public bool InstalledOnly { get => _installedOnly; set => this.RaiseAndSetIfChanged(ref _installedOnly, value); }

    string _status = "";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    GameItemViewModel? _selected;
    public GameItemViewModel? Selected { get => _selected; set => this.RaiseAndSetIfChanged(ref _selected, value); }

    bool _busy;
    public bool Busy { get => _busy; private set => this.RaiseAndSetIfChanged(ref _busy, value); }

    public ReactiveCommand<Unit, Unit> RescanCommand { get; }
    public ReactiveCommand<Unit, Unit> AddGameCommand { get; }
    public ReactiveCommand<Unit, Unit> LaunchCommand { get; }
    public ReactiveCommand<Unit, Unit> RemoveCustomCommand { get; }

    public LibraryViewModel(AppServices services)
    {
        _services = services;
        RescanCommand = ReactiveCommand.CreateFromTask(RescanAsync);
        AddGameCommand = ReactiveCommand.CreateFromTask(AddGameAsync);
        LaunchCommand = ReactiveCommand.Create(LaunchSelected);
        RemoveCustomCommand = ReactiveCommand.CreateFromTask(RemoveCustomAsync);

        this.WhenAnyValue(x => x.SearchText, x => x.SelectedFilter, x => x.InstalledOnly)
            .Throttle(TimeSpan.FromMilliseconds(120), RxApp.MainThreadScheduler)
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
            _all = items.Select(i => new GameItemViewModel(i)).ToList();
            ApplyFilter();
            var installed = items.Count(i => i.Installed);
            Status = $"{items.Count} games · {installed} installed"
                     + (warnings.Count > 0 ? " · " + string.Join(" · ", warnings) : "");
            _ = LoadCoversAsync(_all);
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

    async Task LoadCoversAsync(List<GameItemViewModel> items)
    {
        using var gate = new SemaphoreSlim(4);
        var tasks = items.Where(i => i.Item.CoverUrl != null).Select(async i =>
        {
            await gate.WaitAsync();
            try { await i.LoadCoverAsync(_services.Covers); }
            finally { gate.Release(); }
        }).ToList();
        await Task.WhenAll(tasks);
    }

    void ApplyFilter()
    {
        IEnumerable<GameItemViewModel> q = _all;
        if (SelectedFilter != "All")
            q = q.Where(i => i.Badges.Contains(SelectedFilter, StringComparison.OrdinalIgnoreCase));
        if (InstalledOnly)
            q = q.Where(i => i.Installed);
        var search = SearchText.Trim();
        if (search.Length > 0)
            q = q.Where(i => i.Title.Contains(search, StringComparison.OrdinalIgnoreCase));

        Items.Clear();
        foreach (var i in q) Items.Add(i);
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

    async Task RemoveCustomAsync()
    {
        if (Selected is not { IsCustom: true } sel) return;
        _services.Db.CustomRemove(long.Parse(sel.Item.Entries[0].SourceId));
        Selected = null;
        await RescanAsync();
    }
}
