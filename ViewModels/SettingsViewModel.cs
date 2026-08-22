using System.Reactive;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class SettingsViewModel : ViewModelBase
{
    readonly AppServices _services;
    readonly Func<Task> _refreshLibrary;

    string _itadKey = "";
    public string ItadKey { get => _itadKey; set => this.RaiseAndSetIfChanged(ref _itadKey, value); }

    string _steamApiKey = "";
    public string SteamApiKey { get => _steamApiKey; set => this.RaiseAndSetIfChanged(ref _steamApiKey, value); }

    string _steamId = "";
    public string SteamId { get => _steamId; set => this.RaiseAndSetIfChanged(ref _steamId, value); }

    public IReadOnlyList<CountryOption> CountryOptions { get; } = Countries.All;

    CountryOption _selectedCountry;
    public CountryOption SelectedCountry
    {
        get => _selectedCountry;
        set => this.RaiseAndSetIfChanged(ref _selectedCountry, value);
    }

    string _gogCode = "";
    public string GogCode { get => _gogCode; set => this.RaiseAndSetIfChanged(ref _gogCode, value); }

    string _epicCode = "";
    public string EpicCode { get => _epicCode; set => this.RaiseAndSetIfChanged(ref _epicCode, value); }

    string _gogStatus = "";
    public string GogStatus { get => _gogStatus; set => this.RaiseAndSetIfChanged(ref _gogStatus, value); }

    string _epicStatus = "";
    public string EpicStatus { get => _epicStatus; set => this.RaiseAndSetIfChanged(ref _epicStatus, value); }

    string _status = "";
    public string Status { get => _status; set => this.RaiseAndSetIfChanged(ref _status, value); }

    bool _busy;
    public bool Busy { get => _busy; private set => this.RaiseAndSetIfChanged(ref _busy, value); }

    public string VersionText { get; }

    public ReactiveCommand<Unit, Unit> SaveCommand { get; }
    public ReactiveCommand<Unit, Unit> TestItadKeyCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenItadAppsCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenSteamKeyPageCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenGogLoginCommand { get; }
    public ReactiveCommand<Unit, Unit> ConnectGogCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenEpicLoginCommand { get; }
    public ReactiveCommand<Unit, Unit> ConnectEpicCommand { get; }
    public ReactiveCommand<Unit, Unit> SyncSteamCommand { get; }
    public ReactiveCommand<Unit, Unit> SyncGogCommand { get; }
    public ReactiveCommand<Unit, Unit> SyncEpicCommand { get; }

    public SettingsViewModel(AppServices services, Func<Task> refreshLibrary)
    {
        _services = services;
        _refreshLibrary = refreshLibrary;

        _itadKey = services.Settings.ItadKey ?? "";
        _steamApiKey = services.Settings.SteamApiKey ?? "";
        _steamId = services.Settings.SteamId ?? "";
        _selectedCountry = Countries.Find(services.Settings.Country);
        _gogStatus = services.Settings.GogRefreshToken != null ? "Connected" : "Not connected";
        _epicStatus = services.Settings.EpicRefreshToken != null ? "Connected" : "Not connected";

        var version = typeof(SettingsViewModel).Assembly.GetName().Version;
        VersionText = $"Cogas v{version?.ToString(3) ?? "dev"}";

        SaveCommand = ReactiveCommand.Create(Save);
        TestItadKeyCommand = ReactiveCommand.CreateFromTask(TestItadKeyAsync);
        OpenItadAppsCommand = ReactiveCommand.Create(() => Launcher.OpenUrl("https://isthereanydeal.com/apps/"));
        OpenSteamKeyPageCommand = ReactiveCommand.Create(() => Launcher.OpenUrl("https://steamcommunity.com/dev/apikey"));
        OpenGogLoginCommand = ReactiveCommand.Create(() => Launcher.OpenUrl(GogApi.LoginUrl));
        ConnectGogCommand = ReactiveCommand.CreateFromTask(ConnectGogAsync);
        OpenEpicLoginCommand = ReactiveCommand.Create(() => Launcher.OpenUrl(EpicApi.LoginUrl));
        ConnectEpicCommand = ReactiveCommand.CreateFromTask(ConnectEpicAsync);
        SyncSteamCommand = ReactiveCommand.CreateFromTask(() => SyncAsync("Steam", _services.Library.SyncSteamOwnedAsync));
        SyncGogCommand = ReactiveCommand.CreateFromTask(() => SyncAsync("GOG", _services.Library.SyncGogOwnedAsync));
        SyncEpicCommand = ReactiveCommand.CreateFromTask(() => SyncAsync("Epic", _services.Library.SyncEpicOwnedAsync));
    }

    void Save()
    {
        _services.Settings.ItadKey = ItadKey.Trim();
        _services.Settings.SteamApiKey = SteamApiKey.Trim();
        _services.Settings.SteamId = SteamId.Trim();
        _services.Settings.Country = SelectedCountry.Code;
        Status = "Saved.";
    }

    async Task TestItadKeyAsync()
    {
        try
        {
            Busy = true;
            Save();
            Status = "Testing the IsThereAnyDeal key...";
            var (deals, _, _) = await _services.Itad.DealsAsync(0, 1);
            Status = deals.Count > 0
                ? "Key works — Store and Deals are live."
                : "Key accepted, but no deals came back. Try a different region.";
        }
        catch (ItadException ex) { Status = ex.Message; }
        catch (Exception ex) { Status = "Key test failed: " + ex.Message; }
        finally { Busy = false; }
    }

    async Task ConnectGogAsync()
    {
        var code = GogApi.ExtractCode(GogCode);
        if (code == null)
        {
            Status = "Paste the URL you land on after the GOG login (it contains code=...).";
            return;
        }
        try
        {
            Busy = true;
            var (_, refresh) = await _services.Gog.ExchangeCodeAsync(code);
            _services.Settings.GogRefreshToken = refresh;
            GogStatus = "Connected";
            GogCode = "";
            Status = "GOG account connected — now hit 'Sync owned games'.";
        }
        catch (Exception ex) { Status = "GOG connect failed: " + ex.Message; }
        finally { Busy = false; }
    }

    async Task ConnectEpicAsync()
    {
        var code = EpicApi.ExtractCode(EpicCode);
        if (code == null)
        {
            Status = "Paste the JSON the Epic page shows (it contains authorizationCode).";
            return;
        }
        try
        {
            Busy = true;
            var (_, refresh) = await _services.Epic.ExchangeAuthCodeAsync(code);
            _services.Settings.EpicRefreshToken = refresh;
            EpicStatus = "Connected";
            EpicCode = "";
            Status = "Epic account connected — now hit 'Sync owned games'.";
        }
        catch (Exception ex) { Status = "Epic connect failed: " + ex.Message; }
        finally { Busy = false; }
    }

    async Task SyncAsync(string label, Func<Task<int>> sync)
    {
        try
        {
            Busy = true;
            Save();
            Status = $"Syncing {label} library...";
            var count = await sync();
            Status = $"{label}: {count} owned games synced.";
            await _refreshLibrary();
        }
        catch (Exception ex) { Status = $"{label} sync failed: " + ex.Message; }
        finally { Busy = false; }
    }
}
