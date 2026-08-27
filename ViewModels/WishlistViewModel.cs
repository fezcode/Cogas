using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One game from the account's Steam wishlist, resolved to a name and a
/// live price through the storefront cache.</summary>
public sealed class SteamWishRowViewModel : ViewModelBase
{
    public string AppId { get; }
    public string Name { get; }
    public string PriceText { get; }
    public string DiscountText { get; }
    public bool IsDiscounted => DiscountText.Length > 0;
    public string ReleaseText { get; }

    readonly string? _thumbUrl;

    Bitmap? _thumb;
    public Bitmap? Thumb { get => _thumb; private set => this.RaiseAndSetIfChanged(ref _thumb, value); }

    public ReactiveCommand<Unit, Unit> ViewCommand { get; }

    public SteamWishRowViewModel(string appId, SteamAppDetails page, Action<string, string> viewInApp)
    {
        AppId = appId;
        Name = page.Name ?? $"App {appId}";
        PriceText = Money.Format(page.Price, page.Currency, page.IsFree);
        DiscountText = page.DiscountPercent > 0 ? $"-{page.DiscountPercent}%" : "";
        ReleaseText = page.ReleaseDate ?? "";
        _thumbUrl = page.HeaderImage;
        ViewCommand = ReactiveCommand.Create(() => viewInApp(AppId, Name));
    }

    public async Task LoadThumbAsync(CoverCache covers)
    {
        if (_thumb != null || _thumbUrl == null) return;
        var bmp = await covers.GetAsync(_thumbUrl).ConfigureAwait(false);
        if (bmp != null) await Dispatcher.UIThread.InvokeAsync(() => Thumb = bmp);
    }
}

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
    readonly Action<string, string> _viewSteamApp;
    bool _steamLoadStarted;

    public ObservableCollection<WishlistItemViewModel> Items { get; } = new();

    /// <summary>The account's wishlist on Steam itself, read-only here — editing it
    /// stays on Steam. Separate from Items, which is Cogas's own price-watch list.</summary>
    public ObservableCollection<SteamWishRowViewModel> SteamItems { get; } = new();

    bool _hasSteamWishlist;
    public bool HasSteamWishlist
    {
        get => _hasSteamWishlist;
        private set => this.RaiseAndSetIfChanged(ref _hasSteamWishlist, value);
    }

    string _steamWishlistNote = "";
    /// <summary>e.g. "12 games" or "first 40 of 212" — honest about any cap.</summary>
    public string SteamWishlistNote
    {
        get => _steamWishlistNote;
        private set => this.RaiseAndSetIfChanged(ref _steamWishlistNote, value);
    }

    string _status = "";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    public ReactiveCommand<Unit, Unit> RefreshCommand { get; }
    public ReactiveCommand<WishlistItemViewModel, Unit> RemoveCommand { get; }

    public WishlistViewModel(AppServices services, Action<string, string> viewSteamApp)
    {
        _services = services;
        _viewSteamApp = viewSteamApp;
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

        // Loaded once per success, but a failed attempt may retry on the next visit:
        // each row costs a throttled storefront request only the first time, and the
        // SQLite cache makes every later session free.
        if (!_steamLoadStarted)
        {
            _steamLoadStarted = true;
            _ = LoadSteamWishlistAsync();
        }
    }

    // Enough for any realistic browse, few enough to stay under the storefront's
    // limiter even on a completely cold cache.
    const int SteamWishlistCap = 40;

    async Task LoadSteamWishlistAsync()
    {
        var key = _services.Settings.SteamApiKey;
        var id = _services.Settings.SteamId;
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(id)) return;

        try
        {
            // The setting can hold a vanity name; the wishlist service answers 400
            // for anything that is not a real SteamID64, so resolve first — the
            // same dance the sidebar's player card does.
            if (!id.All(char.IsDigit))
                id = await _services.Steam.ResolveVanityAsync(key, id);
            if (string.IsNullOrWhiteSpace(id))
            {
                Status = "Steam wishlist: could not resolve that Steam ID — check Settings → Steam.";
                return;
            }

            var wished = await _services.Steam.GetWishlistAsync(key, id);
            if (wished.Count == 0)
            {
                Status = "Steam reports an empty wishlist — if yours has games, " +
                         "set your Steam privacy for 'Game details' to Public.";
                return;
            }

            SteamWishlistNote = wished.Count > SteamWishlistCap
                ? $"first {SteamWishlistCap} of {wished.Count}"
                : $"{wished.Count} {(wished.Count == 1 ? "game" : "games")}";

            // Rows land one by one as their pages resolve, so the section fills in
            // front of the user instead of appearing all at once after a long wait.
            foreach (var item in wished.Take(SteamWishlistCap))
            {
                var page = await _services.SteamStore.PageAsync(item.AppId);
                if (page == null || page == SteamAppDetails.Empty) continue;

                var row = new SteamWishRowViewModel(item.AppId, page, _viewSteamApp);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    SteamItems.Add(row);
                    HasSteamWishlist = true;
                });
                _ = row.LoadThumbAsync(_services.Covers);
            }
        }
        catch (Exception ex)
        {
            // The price-watch list above is unaffected; say why the section is
            // missing rather than hiding in silence, and let the next visit retry.
            Status = "Steam wishlist could not be loaded: " + ex.Message;
            _steamLoadStarted = false;
        }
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
