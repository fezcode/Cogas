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

    readonly string? _url;
    public ReactiveCommand<Unit, Unit> OpenCommand { get; }

    public PriceRowViewModel(ItadClient.PriceDeal deal)
    {
        Shop = deal.Shop;
        PriceText = $"{deal.Price:0.00} {deal.Currency}";
        RegularText = deal.Cut > 0 ? $"{deal.Regular:0.00}" : "";
        CutText = deal.Cut > 0 ? $"-{deal.Cut}%" : "";
        _url = deal.Url;
        OpenCommand = ReactiveCommand.Create(() =>
        {
            if (_url != null) Launcher.OpenUrl(_url);
        });
    }
}

public sealed class StoreResultViewModel : ViewModelBase
{
    public string Id { get; }
    public string Title { get; }
    public ObservableCollection<PriceRowViewModel> Prices { get; } = new();

    string _historyLowText = "";
    public string HistoryLowText { get => _historyLowText; set => this.RaiseAndSetIfChanged(ref _historyLowText, value); }

    public bool Loaded { get; set; }

    public StoreResultViewModel(string id, string title)
    {
        Id = id;
        Title = title;
    }
}

public sealed class StoreViewModel : ViewModelBase
{
    readonly AppServices _services;

    string _query = "";
    public string Query { get => _query; set => this.RaiseAndSetIfChanged(ref _query, value); }

    string _status = "Search every store at once. Prices come from IsThereAnyDeal.";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    public ObservableCollection<StoreResultViewModel> Results { get; } = new();

    StoreResultViewModel? _selected;
    public StoreResultViewModel? Selected { get => _selected; set => this.RaiseAndSetIfChanged(ref _selected, value); }

    public ReactiveCommand<Unit, Unit> SearchCommand { get; }
    public ReactiveCommand<Unit, Unit> AddToWishlistCommand { get; }

    public StoreViewModel(AppServices services)
    {
        _services = services;
        SearchCommand = ReactiveCommand.CreateFromTask(SearchAsync);
        AddToWishlistCommand = ReactiveCommand.Create(AddToWishlist);

        this.WhenAnyValue(x => x.Selected).Subscribe(s =>
        {
            if (s != null) _ = LoadPricesAsync(s);
        });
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
            foreach (var r in results) Results.Add(new StoreResultViewModel(r.Id, r.Title));
            Status = results.Count == 0 ? $"No results for '{q}'." : $"{results.Count} results.";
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
                foreach (var d in game.Deals) result.Prices.Add(new PriceRowViewModel(d));
                result.HistoryLowText = game.HistoryLow != null
                    ? $"Historical low: {game.HistoryLow:0.00}"
                    : "";
                if (game.Deals.Count == 0) result.HistoryLowText = "No store currently lists this game.";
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
