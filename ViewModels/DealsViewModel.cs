using System.Collections.ObjectModel;
using System.Reactive;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One capsule in the Steam specials strip. Clicking it opens the game's
/// page on the Store's Steam tab rather than a browser.</summary>
public sealed class SteamDealViewModel : ViewModelBase
{
    public string AppId { get; }
    public string Name { get; }
    public string PriceText { get; }
    public string OriginalText { get; }
    public string CutText { get; }

    readonly string? _capsuleUrl;

    Bitmap? _capsule;
    public Bitmap? Capsule { get => _capsule; private set => this.RaiseAndSetIfChanged(ref _capsule, value); }

    public ReactiveCommand<Unit, Unit> ViewCommand { get; }

    public SteamDealViewModel(SteamFeaturedItem item, Action<string, string> viewInApp)
    {
        AppId = item.AppId;
        Name = item.Name;
        _capsuleUrl = item.Capsule;
        PriceText = Money.Format(item.Price, item.Currency, freeWhenNull: false);
        OriginalText = Money.Format(item.OriginalPrice, item.Currency, freeWhenNull: false);
        CutText = item.DiscountPercent > 0 ? $"-{item.DiscountPercent}%" : "";
        ViewCommand = ReactiveCommand.Create(() => viewInApp(item.AppId, item.Name));
    }

    public async Task LoadCapsuleAsync(CoverCache covers)
    {
        if (_capsule != null || _capsuleUrl == null) return;
        var bmp = await covers.GetAsync(_capsuleUrl).ConfigureAwait(false);
        if (bmp != null) await Dispatcher.UIThread.InvokeAsync(() => Capsule = bmp);
    }
}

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

/// <summary>One card in the Epic giveaway strip: free this week, or announced next.</summary>
public sealed class EpicFreeViewModel : ViewModelBase
{
    public string Name { get; }
    public bool FreeNow { get; }
    /// <summary>"Free until 4 Sep" or "Free from 4 Sep".</summary>
    public string WindowText { get; }

    readonly string? _imageUrl;

    Bitmap? _image;
    public Bitmap? Image { get => _image; private set => this.RaiseAndSetIfChanged(ref _image, value); }

    public ReactiveCommand<Unit, Unit> OpenCommand { get; }

    public EpicFreeViewModel(EpicFreeGame game)
    {
        Name = game.Title;
        FreeNow = game.FreeNow;
        _imageUrl = game.ImageUrl;
        WindowText = game.FreeNow
            ? game.EndUtc is { } end ? $"Free until {end.ToLocalTime():d MMM}" : "Free this week"
            : game.StartUtc is { } start ? $"Free from {start.ToLocalTime():d MMM}" : "Coming up";
        // Epic pages have no native render in Cogas, so this one opens the browser.
        OpenCommand = ReactiveCommand.Create(() =>
        {
            if (game.Url != null) Launcher.OpenUrl(game.Url);
        });
    }

    public async Task LoadImageAsync(CoverCache covers)
    {
        if (_image != null || _imageUrl == null) return;
        var bmp = await covers.GetAsync(_imageUrl).ConfigureAwait(false);
        if (bmp != null) await Dispatcher.UIThread.InvokeAsync(() => Image = bmp);
    }
}

public sealed class DealsViewModel : ViewModelBase
{
    readonly AppServices _services;
    readonly Action<string, string> _viewSteamApp;
    bool _loadedOnce;
    bool _steamLoadedOnce;
    int _offset;

    public ObservableCollection<DealViewModel> Deals { get; } = new();

    /// <summary>Steam's own specials shelf. Needs no key of any kind, so the tab has
    /// something live in it even before IsThereAnyDeal is connected.</summary>
    public ObservableCollection<SteamDealViewModel> SteamDeals { get; } = new();

    bool _hasSteamDeals;
    public bool HasSteamDeals { get => _hasSteamDeals; private set => this.RaiseAndSetIfChanged(ref _hasSteamDeals, value); }

    /// <summary>Epic's weekly giveaway — also keyless and account-free.</summary>
    public ObservableCollection<EpicFreeViewModel> EpicFree { get; } = new();

    bool _hasEpicFree;
    public bool HasEpicFree { get => _hasEpicFree; private set => this.RaiseAndSetIfChanged(ref _hasEpicFree, value); }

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

    public DealsViewModel(AppServices services, Action goToSettings, Action<string, string> viewSteamApp)
    {
        _services = services;
        _viewSteamApp = viewSteamApp;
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
        // The Steam strip is keyless, so it loads regardless of the ITAD state.
        if (!_steamLoadedOnce)
        {
            _steamLoadedOnce = true;
            _ = LoadSteamSpecialsAsync();
            _ = LoadEpicFreeAsync();
        }
        if (!_loadedOnce && !NeedsKey) await RefreshAsync();
    }

    async Task RefreshAsync()
    {
        RefreshKeyState();
        _ = LoadSteamSpecialsAsync();
        _ = LoadEpicFreeAsync();
        if (NeedsKey) return;
        Deals.Clear();
        _offset = 0;
        HasMore = false;
        await LoadPageAsync();
        _loadedOnce = true;
    }

    async Task LoadSteamSpecialsAsync()
    {
        try
        {
            var featured = await _services.SteamStore.FeaturedAsync();
            if (featured.Specials.Count == 0) return;

            SteamDeals.Clear();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in featured.Specials)
            {
                if (!seen.Add(item.AppId)) continue;
                SteamDeals.Add(new SteamDealViewModel(item, _viewSteamApp));
            }
            HasSteamDeals = SteamDeals.Count > 0;

            foreach (var deal in SteamDeals.ToList())
                _ = deal.LoadCapsuleAsync(_services.Covers);
        }
        catch
        {
            // The strip is a bonus on top of the ITAD feed; a fetch that fails
            // just leaves it hidden.
        }
    }

    async Task LoadEpicFreeAsync()
    {
        try
        {
            var games = await _services.Epic.FreeGamesAsync(_services.Settings.Country);
            if (games.Count == 0) return;

            EpicFree.Clear();
            foreach (var game in games)
                EpicFree.Add(new EpicFreeViewModel(game));
            HasEpicFree = EpicFree.Count > 0;

            foreach (var vm in EpicFree.ToList())
                _ = vm.LoadImageAsync(_services.Covers);
        }
        catch
        {
            // Same as the Steam strip: absent, not broken.
        }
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
