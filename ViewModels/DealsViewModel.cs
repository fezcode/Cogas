using System.Collections.ObjectModel;
using System.Reactive;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class DealViewModel
{
    public string Title { get; }
    public string Shop { get; }
    public string PriceText { get; }
    public string RegularText { get; }
    public string CutText { get; }

    public ReactiveCommand<Unit, Unit> BuyCommand { get; }
    public ReactiveCommand<Unit, Unit> WishlistCommand { get; }

    public DealViewModel(ItadClient.Deal deal, Db db, Action<string> status)
    {
        Title = deal.Title;
        Shop = deal.Shop;
        PriceText = $"{deal.Price:0.00} {deal.Currency}";
        RegularText = $"{deal.Regular:0.00}";
        CutText = deal.Cut > 0 ? $"-{deal.Cut}%" : "";
        BuyCommand = ReactiveCommand.Create(() =>
        {
            if (deal.Url != null) Launcher.OpenUrl(deal.Url);
        });
        WishlistCommand = ReactiveCommand.Create(() =>
        {
            db.WishlistAdd(deal.GameId, deal.Title);
            status($"Added '{deal.Title}' to the wishlist.");
        });
    }
}

public sealed class DealsViewModel : ViewModelBase
{
    readonly AppServices _services;
    bool _loadedOnce;
    int _offset;

    public ObservableCollection<DealViewModel> Deals { get; } = new();

    string _status = "";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    bool _hasMore;
    public bool HasMore { get => _hasMore; private set => this.RaiseAndSetIfChanged(ref _hasMore, value); }

    bool _needsKey;
    public bool NeedsKey { get => _needsKey; private set => this.RaiseAndSetIfChanged(ref _needsKey, value); }

    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }
    public ReactiveCommand<Unit, Unit> LoadMoreCommand { get; }
    public ReactiveCommand<Unit, Unit> GetKeyCommand { get; }
    public ReactiveCommand<Unit, Unit> GoToSettingsCommand { get; }

    public DealsViewModel(AppServices services, Action goToSettings)
    {
        _services = services;
        RefreshCommand = ReactiveCommand.CreateFromTask(RefreshAsync);
        LoadMoreCommand = ReactiveCommand.CreateFromTask(LoadPageAsync);
        GetKeyCommand = ReactiveCommand.Create(() => Launcher.OpenUrl("https://isthereanydeal.com/apps/"));
        GoToSettingsCommand = ReactiveCommand.Create(goToSettings);
        RefreshKeyState();
    }

    public void RefreshKeyState()
    {
        NeedsKey = !_services.Itad.HasKey;
        if (NeedsKey) Status = "The deals feed needs a free IsThereAnyDeal API key.";
    }

    public async Task EnsureLoadedAsync()
    {
        if (!_loadedOnce && !NeedsKey) await RefreshAsync();
    }

    async Task RefreshAsync()
    {
        RefreshKeyState();
        if (NeedsKey) return;
        Deals.Clear();
        _offset = 0;
        HasMore = false;
        await LoadPageAsync();
        _loadedOnce = true;
    }

    async Task LoadPageAsync()
    {
        try
        {
            Status = "Loading deals...";
            var (deals, hasMore, nextOffset) = await _services.Itad.DealsAsync(_offset);
            foreach (var d in deals)
                Deals.Add(new DealViewModel(d, _services.Db, s => Status = s));
            HasMore = hasMore;
            _offset = nextOffset;
            Status = $"{Deals.Count} deals · region {_services.Settings.Country}";
        }
        catch (ItadException ex) { Status = ex.Message; }
        catch (Exception ex) { Status = "Loading deals failed: " + ex.Message; }
    }
}
