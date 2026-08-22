using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class WishlistItemViewModel : ViewModelBase
{
    readonly Action<string, decimal?> _saveTarget;

    public string Id { get; }
    public string Title { get; }

    string _targetText;
    public string TargetText
    {
        get => _targetText;
        set
        {
            this.RaiseAndSetIfChanged(ref _targetText, value);
            _saveTarget(Id, ParseTarget(value));
        }
    }

    string _currentText;
    public string CurrentText { get => _currentText; set => this.RaiseAndSetIfChanged(ref _currentText, value); }

    string _lowText;
    public string LowText { get => _lowText; set => this.RaiseAndSetIfChanged(ref _lowText, value); }

    bool _atTarget;
    public bool AtTarget { get => _atTarget; set => this.RaiseAndSetIfChanged(ref _atTarget, value); }

    public WishlistItemViewModel(WishlistRow row, Action<string, decimal?> saveTarget)
    {
        _saveTarget = saveTarget;
        Id = row.ItadId;
        Title = row.Title;
        _targetText = row.Target?.ToString("0.##", CultureInfo.InvariantCulture) ?? "";
        _currentText = FormatCurrent(row.LastPrice, row.LastShop, row.LastCut);
        _lowText = row.HistoryLow != null ? $"low {row.HistoryLow:0.00}" : "";
        _atTarget = row.AtTarget;
    }

    public static decimal? ParseTarget(string text) =>
        decimal.TryParse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v > 0
            ? v : null;

    public static string FormatCurrent(decimal? price, string? shop, int? cut)
    {
        if (price == null) return "no price yet — refresh";
        var s = $"{price:0.00}" + (shop != null ? $" at {shop}" : "");
        if (cut is > 0) s += $" (-{cut}%)";
        return s;
    }
}

public sealed class WishlistViewModel : ViewModelBase
{
    readonly AppServices _services;

    public ObservableCollection<WishlistItemViewModel> Items { get; } = new();

    string _status = "";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }
    public ReactiveCommand<WishlistItemViewModel, Unit> RemoveCommand { get; }

    public WishlistViewModel(AppServices services)
    {
        _services = services;
        RefreshCommand = ReactiveCommand.CreateFromTask(RefreshPricesAsync);
        RemoveCommand = ReactiveCommand.Create<WishlistItemViewModel>(Remove);
    }

    public void Load()
    {
        Items.Clear();
        foreach (var row in _services.Db.WishlistAll())
            Items.Add(new WishlistItemViewModel(row, _services.Db.WishlistSetTarget));
        if (Items.Count == 0)
            Status = "Wishlist is empty — add games from Store or Deals.";
        else if (string.IsNullOrEmpty(Status))
            Status = $"{Items.Count} wished games.";
    }

    async Task RefreshPricesAsync()
    {
        if (Items.Count == 0) return;
        try
        {
            Status = "Checking prices...";
            var prices = await _services.Itad.PricesAsync(Items.Select(i => i.Id));
            var byId = prices.ToDictionary(p => p.Id);
            var hits = 0;

            foreach (var item in Items)
            {
                if (!byId.TryGetValue(item.Id, out var game)) continue;
                var best = game.Deals.OrderBy(d => d.Price).FirstOrDefault();
                var target = WishlistItemViewModel.ParseTarget(item.TargetText);
                var atTarget = best != null &&
                               ((target != null && best.Price <= target) ||
                                (game.HistoryLow != null && best.Price <= game.HistoryLow));
                if (atTarget) hits++;

                _services.Db.WishlistUpdatePrice(
                    item.Id, best?.Price, best?.Shop, best?.Cut, game.HistoryLow, atTarget);

                item.CurrentText = WishlistItemViewModel.FormatCurrent(best?.Price, best?.Shop, best?.Cut);
                item.LowText = game.HistoryLow != null ? $"low {game.HistoryLow:0.00}" : "";
                item.AtTarget = atTarget;
            }
            Status = hits > 0
                ? $"Prices updated — {hits} game(s) at target or historical low!"
                : "Prices updated.";
        }
        catch (ItadException ex) { Status = ex.Message; }
        catch (Exception ex) { Status = "Price check failed: " + ex.Message; }
    }

    void Remove(WishlistItemViewModel item)
    {
        _services.Db.WishlistRemove(item.Id);
        Items.Remove(item);
        Status = $"Removed '{item.Title}'.";
    }
}
