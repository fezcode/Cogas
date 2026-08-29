using System.Collections.ObjectModel;
using System.Globalization;
using System.Reactive;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One game from the account's Steam wishlist, as the storefront's bulk
/// lookup describes it: name, live price, release, header image.</summary>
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

    public SteamWishRowViewModel(SteamStoreItem item, Action<string, string> viewInApp)
    {
        AppId = item.AppId;
        Name = item.Name;
        PriceText = item.PriceText;
        DiscountText = item.DiscountPercent > 0 ? $"-{item.DiscountPercent}%" : "";
        ReleaseText = item.IsComingSoon
            ? "Coming soon"
            : item.ReleaseUtc?.ToString("d MMM yyyy", CultureInfo.InvariantCulture) ?? "";
        _thumbUrl = item.HeaderImage;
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
    bool _steamLoading;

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
    /// <summary>e.g. "212 games", or "210 of 212 — 2 are no longer on the store"
    /// when Steam would not answer for some of them.</summary>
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
        RefreshStatus();

        // Loaded once per success, but a failed attempt may retry on the next visit.
        if (!_steamLoadStarted)
        {
            _steamLoadStarted = true;
            _ = LoadSteamWishlistAsync();
        }
    }

    bool SteamConfigured =>
        !string.IsNullOrWhiteSpace(_services.Settings.SteamApiKey) &&
        !string.IsNullOrWhiteSpace(_services.Settings.SteamId);

    /// <summary>
    /// The status bar sums up both lists — the price watches kept here and the
    /// wishlist read from Steam — so it never calls the page empty while the Steam
    /// section below is full.
    /// </summary>
    void RefreshStatus()
    {
        var steam = SteamItems.Count;
        var steamPart = _steamLoading
            ? "loading your Steam wishlist…"
            : steam > 0
                ? $"{steam} {(steam == 1 ? "game" : "games")} on your Steam wishlist"
                : null;

        if (Items.Count == 0 && steamPart == null)
        {
            Status = SteamConfigured
                ? "Wishlist is empty — add games from Store or Deals."
                : "Wishlist is empty — add games from Store or Deals, or connect Steam in Settings to see your Steam wishlist.";
            return;
        }

        var watches = Items.Count == 0
            ? "No price watches yet"
            : $"{Items.Count} wished {(Items.Count == 1 ? "game" : "games")}";
        Status = steamPart == null ? watches + "." : $"{watches} · {steamPart}.";
    }

    async Task LoadSteamWishlistAsync()
    {
        if (!SteamConfigured) return;
        var key = _services.Settings.SteamApiKey;
        var id = _services.Settings.SteamId;

        // A retry after a failure part-way through must not double up what landed.
        SteamItems.Clear();
        HasSteamWishlist = false;
        _steamLoading = true;
        RefreshStatus();

        try
        {
            // The setting can hold a vanity name; the wishlist service answers 400
            // for anything that is not a real SteamID64, so resolve first — the
            // same dance the sidebar's player card does.
            if (!id.All(char.IsDigit))
                id = await _services.Steam.ResolveVanityAsync(key, id);
            if (string.IsNullOrWhiteSpace(id))
            {
                _steamLoading = false;
                Status = "Steam wishlist: could not resolve that Steam ID — check Settings → Steam.";
                return;
            }

            var wished = await _services.Steam.GetWishlistAsync(key, id);
            if (wished.Count == 0)
            {
                _steamLoading = false;
                Status = "Steam reports an empty wishlist — if yours has games, " +
                         "set your Steam privacy for 'Game details' to Public.";
                return;
            }

            SteamWishlistNote = $"{wished.Count} {(wished.Count == 1 ? "game" : "games")}";

            // The whole list, nothing capped: the bulk lookup answers fifty games a
            // call, so even a huge wishlist is a handful of requests. Each batch
            // lands as it arrives, so the section fills in front of the user rather
            // than appearing all at once after a wait.
            var shown = 0;
            var ids = wished.Select(w => w.AppId).ToList();
            await foreach (var batch in _services.SteamStore.ItemsAsync(ids))
            {
                var rows = batch.Select(item => new SteamWishRowViewModel(item, _viewSteamApp)).ToList();
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    foreach (var row in rows) SteamItems.Add(row);
                    HasSteamWishlist = SteamItems.Count > 0;
                    RefreshStatus();
                });
                shown += rows.Count;
                foreach (var row in rows) _ = row.LoadThumbAsync(_services.Covers);
            }

            // Honest about anything Steam would not answer for: a delisted or
            // region-locked game is still on the wishlist, just not showable.
            var missing = wished.Count - shown;
            if (missing > 0)
                SteamWishlistNote =
                    $"{shown} of {wished.Count} — {missing} {(missing == 1 ? "is" : "are")} no longer on the store";

            _steamLoading = false;
            await Dispatcher.UIThread.InvokeAsync(RefreshStatus);
        }
        catch (Exception ex)
        {
            // The price-watch list above is unaffected; say why the section is
            // missing rather than hiding in silence, and let the next visit retry.
            _steamLoading = false;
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
