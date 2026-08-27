using System.Collections.ObjectModel;
using System.Reactive;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class PriceRowViewModel
{
    public string Shop { get; }
    public string PriceText { get; }
    public string RegularText { get; }
    public string CutText { get; }
    public bool IsBest { get; }

    readonly string? _url;
    public ReactiveCommand<Unit, Unit> BuyCommand { get; }

    public PriceRowViewModel(ItadClient.PriceDeal deal, bool isBest)
    {
        Shop = deal.Shop;
        IsBest = isBest;
        PriceText = $"{deal.Price:0.00} {deal.Currency}";
        RegularText = deal.Cut > 0 ? $"{deal.Regular:0.00}" : "";
        CutText = deal.Cut > 0 ? $"-{deal.Cut}%" : "";
        _url = deal.Url;
        BuyCommand = ReactiveCommand.Create(() =>
        {
            if (_url != null) Launcher.OpenUrl(_url);
        });
    }
}

public sealed class StoreResultViewModel : ViewModelBase
{
    public string Id { get; }
    public string Title { get; }
    public string? Slug { get; }
    public ObservableCollection<PriceRowViewModel> Prices { get; } = new();

    string _historyLowText = "";
    public string HistoryLowText { get => _historyLowText; set => this.RaiseAndSetIfChanged(ref _historyLowText, value); }

    public bool Loaded { get; set; }
    public bool HasItadPage => Slug != null;

    public ReactiveCommand<Unit, Unit> OpenItadPageCommand { get; }

    public StoreResultViewModel(string id, string title, string? slug)
    {
        Id = id;
        Title = title;
        Slug = slug;
        OpenItadPageCommand = ReactiveCommand.Create(() =>
        {
            if (Slug != null) Launcher.OpenUrl($"https://isthereanydeal.com/game/{Slug}/info/");
        });
    }
}

public sealed class StoreViewModel : ViewModelBase
{
    readonly AppServices _services;
    readonly Action _goToSettings;

    string _query = "";
    public string Query { get => _query; set => this.RaiseAndSetIfChanged(ref _query, value); }

    string _status = "";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    bool _needsKey;
    public bool NeedsKey { get => _needsKey; private set => this.RaiseAndSetIfChanged(ref _needsKey, value); }

    int _selectedTab;
    /// <summary>0 = Deals (IsThereAnyDeal), 1 = Steam.</summary>
    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedTab, value);
            this.RaisePropertyChanged(nameof(ActiveStatus));
            this.RaisePropertyChanged(nameof(IsDealsTab));
            this.RaisePropertyChanged(nameof(IsSteamTab));
        }
    }

    // The segmented switcher binds these rather than comparing SelectedTab in XAML,
    // which compiled bindings cannot do.
    public bool IsDealsTab => SelectedTab == 0;
    public bool IsSteamTab => SelectedTab == 1;

    public ReactiveCommand<Unit, Unit> ShowDealsCommand { get; }
    public ReactiveCommand<Unit, Unit> ShowSteamCommand { get; }

    public string ActiveStatus => SelectedTab == 1 ? Steam.Status : Status;

    public ObservableCollection<StoreResultViewModel> Results { get; } = new();

    StoreResultViewModel? _selected;
    public StoreResultViewModel? Selected { get => _selected; set => this.RaiseAndSetIfChanged(ref _selected, value); }

    public ReactiveCommand<Unit, Unit> SearchCommand { get; }
    public ReactiveCommand<Unit, Unit> AddToWishlistCommand { get; }
    public ReactiveCommand<Unit, Unit> GetKeyCommand { get; }
    public ReactiveCommand<Unit, Unit> GoToSettingsCommand { get; }

    /// <summary>
    /// The Steam tab. Separate view model because it shares nothing with the deals
    /// search but the screen it sits on — different source, different shape, and it
    /// needs no API key.
    /// </summary>
    public SteamStoreViewModel Steam { get; }

    public StoreViewModel(AppServices services, Action goToSettings,
        Func<string, Models.SteamOwnership> steamOwnership)
    {
        _services = services;
        _goToSettings = goToSettings;
        Steam = new SteamStoreViewModel(services, steamOwnership);
        ShowDealsCommand = ReactiveCommand.Create(() => { SelectedTab = 0; });
        ShowSteamCommand = ReactiveCommand.Create(() =>
        {
            SelectedTab = 1;
            _ = Steam.EnsureFeaturedAsync();
        });

        // One status bar serves both tabs, so it follows whichever is in front.
        this.WhenAnyValue(x => x.Status).Subscribe(_ => this.RaisePropertyChanged(nameof(ActiveStatus)));
        Steam.WhenAnyValue(x => x.Status).Subscribe(_ => this.RaisePropertyChanged(nameof(ActiveStatus)));
        SearchCommand = ReactiveCommand.CreateFromTask(SearchAsync);
        AddToWishlistCommand = ReactiveCommand.Create(AddToWishlist);
        GetKeyCommand = ReactiveCommand.Create(() => Launcher.OpenUrl("https://isthereanydeal.com/apps/"));
        GoToSettingsCommand = ReactiveCommand.Create(goToSettings);
        RefreshKeyState();

        this.WhenAnyValue(x => x.Selected).Subscribe(s =>
        {
            if (s != null) _ = LoadPricesAsync(s);
        });
    }

    public void RefreshKeyState()
    {
        NeedsKey = !_services.Itad.HasKey;
        if (NeedsKey)
            Status = "Store search needs a free IsThereAnyDeal API key.";
        else if (Results.Count == 0)
            Status = "Search any game to compare its price in every store.";
    }

    /// <summary>Called when the page comes to the front, so an already-active Steam
    /// tab fills with the front page without another click.</summary>
    public void OnOpened()
    {
        RefreshKeyState();
        if (IsSteamTab) _ = Steam.EnsureFeaturedAsync();
    }

    /// <summary>Lands on the Steam tab showing one app's page — the jump the Deals
    /// and Wishlist tabs use.</summary>
    public void ShowSteamApp(string appId, string name)
    {
        SelectedTab = 1;
        Steam.ShowApp(appId, name);
    }

    /// <summary>Lands on the Steam tab browsing one tag — how a tag clicked in the
    /// library drawer arrives here.</summary>
    public void ShowSteamTagSearch(string tagName)
    {
        SelectedTab = 1;
        _ = Steam.SearchByTagNameAsync(tagName);
    }

    async Task SearchAsync()
    {
        var q = Query.Trim();
        if (q.Length == 0) return;
        try
        {
            Status = $"Searching for '{q}'...";
            var results = await _services.Itad.SearchAsync(q);
            Results.Clear();
            foreach (var r in results) Results.Add(new StoreResultViewModel(r.Id, r.Title, r.Slug));
            Status = results.Count == 0 ? $"No results for '{q}'." : $"{results.Count} results — pick one for prices.";
        }
        catch (ItadException ex) { Status = ex.Message; }
        catch (Exception ex) { Status = "Search failed: " + ex.Message; }
    }

    async Task LoadPricesAsync(StoreResultViewModel result)
    {
        if (result.Loaded) return;
        try
        {
            var prices = await _services.Itad.PricesAsync(new[] { result.Id });
            var game = prices.FirstOrDefault(p => p.Id == result.Id);
            result.Prices.Clear();
            if (game != null)
            {
                for (var i = 0; i < game.Deals.Count; i++)
                    result.Prices.Add(new PriceRowViewModel(game.Deals[i], isBest: i == 0));
                result.HistoryLowText = game.HistoryLow != null
                    ? $"Historical low  {game.HistoryLow:0.00}"
                    : "";
                if (game.Deals.Count == 0) result.HistoryLowText = "No store currently lists this game in your region.";
            }
            result.Loaded = true;
        }
        catch (ItadException ex) { Status = ex.Message; }
        catch (Exception ex) { Status = "Price lookup failed: " + ex.Message; }
    }

    void AddToWishlist()
    {
        if (Selected == null) return;
        _services.Db.WishlistAdd(Selected.Id, Selected.Title);
        Status = $"Added '{Selected.Title}' to the wishlist.";
    }
}
