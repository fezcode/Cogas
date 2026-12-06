using System.Reactive;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class SettingsViewModel : ViewModelBase
{
    readonly AppServices _services;
    readonly Func<Task> _refreshLibrary;

    // Saved snapshots for dirty checking & reversion
    string _savedItadKey = "";
    string _savedRawgKey = "";
    string _savedSteamApiKey = "";
    string _savedSteamId = "";
    string _savedCountryCode = "";
    string _savedThemeKey = "";
    string _savedFontKey = "";

    string _itadKey = "";
    public string ItadKey
    {
        get => _itadKey;
        set
        {
            this.RaiseAndSetIfChanged(ref _itadKey, value);
            UpdateDirtyState();
        }
    }

    string _rawgKey = "";
    public string RawgKey
    {
        get => _rawgKey;
        set
        {
            this.RaiseAndSetIfChanged(ref _rawgKey, value);
            UpdateDirtyState();
        }
    }

    string _steamApiKey = "";
    public string SteamApiKey
    {
        get => _steamApiKey;
        set
        {
            this.RaiseAndSetIfChanged(ref _steamApiKey, value);
            UpdateDirtyState();
        }
    }

    string _steamId = "";
    public string SteamId
    {
        get => _steamId;
        set
        {
            this.RaiseAndSetIfChanged(ref _steamId, value);
            UpdateDirtyState();
        }
    }

    public IReadOnlyList<CountryOption> CountryOptions { get; } = Countries.All;

    CountryOption _selectedCountry;
    public CountryOption SelectedCountry
    {
        get => _selectedCountry;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedCountry, value);
            UpdateDirtyState();
        }
    }

    public IReadOnlyList<ThemeDefinition> Themes => ThemeCatalog.Themes;

    ThemeDefinition _selectedTheme;
    public ThemeDefinition SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedTheme, value);
            if (value != null)
            {
                ThemeManager.ApplyTheme(value);
            }
            this.RaisePropertyChanged(nameof(IsGlassSelected));
            this.RaisePropertyChanged(nameof(IsFinderSelected));
            UpdateDirtyState();
        }
    }

    // ---- Atelier Glass appearance -------------------------------------------
    // The same five controls as Atelier's Appearance dialog. Each applies as it
    // moves, so the window itself is the preview; Save writes them, Discard
    // puts the saved ones back.

    GlassAppearance _glass;
    GlassAppearance _savedGlass;
    bool _glassSyncing;

    // What is worn, not what is selected: the two differ only under --theme, and
    // the controls act on the glass that is on screen.
    public bool IsGlassSelected => ChromeHost.Current == ChromeStyle.Glass;

    public IReadOnlyList<BackdropMaterial> GlassMaterials { get; } = Enum.GetValues<BackdropMaterial>();

    public IReadOnlyList<GlassTintOption> GlassTints { get; } =
        GlassPalette.Presets.Select(p => new GlassTintOption(p.Name, p.Color)).ToList();

    public BackdropMaterial GlassMaterial
    {
        get => _glass.Material;
        set { if (value != _glass.Material) ChangeGlass(a => a.Material = value); }
    }

    /// <summary>The preset the tint matches, or none once the hue has been turned by hand.</summary>
    public GlassTintOption? SelectedGlassTint
    {
        get => GlassTints.FirstOrDefault(t => t.Color == _glass.TintColor);
        set
        {
            if (value == null || _glassSyncing || value.Color == _glass.TintColor) return;
            ChangeGlass(a => a.Tint = value.Color.ToString());
        }
    }

    public double GlassHue
    {
        get => _glass.TintColor.ToHsv().H;
        set
        {
            if (_glassSyncing || Math.Abs(value - GlassHue) < 0.5) return;
            ChangeGlass(a => a.Tint = GlassPalette.WithHue(a.TintColor, value).ToString());
        }
    }

    public double GlassGlassiness
    {
        get => Math.Round(_glass.Glassiness * 100);
        set { if (Math.Round(value) != GlassGlassiness) ChangeGlass(a => a.Glassiness = Math.Round(value) / 100); }
    }

    public double GlassTransparency
    {
        get => Math.Round(_glass.Transparency * 100);
        set { if (Math.Round(value) != GlassTransparency) ChangeGlass(a => a.Transparency = Math.Round(value) / 100); }
    }

    public double GlassColorLevel
    {
        get => Math.Round(_glass.ColorLevel * 100);
        set { if (Math.Round(value) != GlassColorLevel) ChangeGlass(a => a.ColorLevel = Math.Round(value) / 100); }
    }

    public string GlassGlassinessText => $"{GlassGlassiness:0}%";
    public string GlassTransparencyText => $"{GlassTransparency:0}%";
    public string GlassColorLevelText => $"{GlassColorLevel:0}%";

    /// <summary>Transparency means nothing on a solid backdrop.</summary>
    public bool GlassTransparencyEnabled => _glass.Material != BackdropMaterial.Solid;

    public ReactiveCommand<Unit, Unit> ResetGlassCommand { get; }

    void ChangeGlass(Action<GlassAppearance> change)
    {
        change(_glass);
        _glass = _glass.Normalised();
        GlassTheme.Apply(_glass);
        RaiseGlass();
        UpdateDirtyState();
    }

    void RaiseGlass()
    {
        // The controls answer a raise by writing their value back; that echo is
        // not a change.
        _glassSyncing = true;
        try
        {
            foreach (var name in new[]
                     {
                         nameof(GlassMaterial), nameof(SelectedGlassTint), nameof(GlassHue),
                         nameof(GlassGlassiness), nameof(GlassTransparency), nameof(GlassColorLevel),
                         nameof(GlassGlassinessText), nameof(GlassTransparencyText),
                         nameof(GlassColorLevelText), nameof(GlassTransparencyEnabled),
                     })
                this.RaisePropertyChanged(name);
        }
        finally
        {
            _glassSyncing = false;
        }
    }

    // ---- Binder appearance ---------------------------------------------------
    // Binder's own preferences: theme, accent, the two transparencies, reduce
    // transparency, and where the window buttons go. Same rule as the glass:
    // live as they move, written on Save, put back on Discard.

    FinderAppearance _finder;
    FinderAppearance _savedFinder;
    bool _finderSyncing;

    public bool IsFinderSelected => ChromeHost.Current == ChromeStyle.Finder;

    public IReadOnlyList<FinderThemeChoice> FinderThemes { get; } = Enum.GetValues<FinderThemeChoice>();
    public IReadOnlyList<WindowButtonsPlacement> FinderButtonPlacements { get; } = Enum.GetValues<WindowButtonsPlacement>();

    public IReadOnlyList<GlassTintOption> FinderAccents { get; } =
        FinderPalette.Accents.Select(p => new GlassTintOption(p.Name, p.Color)).ToList();

    public FinderThemeChoice FinderThemeChoice
    {
        get => _finder.Theme;
        set { if (value != _finder.Theme) ChangeFinder(a => a.Theme = value); }
    }

    public GlassTintOption? SelectedFinderAccent
    {
        get => FinderAccents.FirstOrDefault(t => t.Color == _finder.AccentColor);
        set
        {
            if (value == null || _finderSyncing || value.Color == _finder.AccentColor) return;
            ChangeFinder(a => a.Accent = $"#{value.Color.R:X2}{value.Color.G:X2}{value.Color.B:X2}");
        }
    }

    public double FinderWindowTransparency
    {
        get => Math.Round(_finder.WindowTransparency * 100);
        set { if (Math.Round(value) != FinderWindowTransparency) ChangeFinder(a => a.WindowTransparency = Math.Round(value) / 100); }
    }

    public double FinderSidebarTransparency
    {
        get => Math.Round(_finder.SidebarTransparency * 100);
        set { if (Math.Round(value) != FinderSidebarTransparency) ChangeFinder(a => a.SidebarTransparency = Math.Round(value) / 100); }
    }

    public bool FinderReduceTransparency
    {
        get => _finder.ReduceTransparency;
        set { if (value != _finder.ReduceTransparency) ChangeFinder(a => a.ReduceTransparency = value); }
    }

    public WindowButtonsPlacement FinderWindowButtons
    {
        get => _finder.WindowButtons;
        set { if (value != _finder.WindowButtons) ChangeFinder(a => a.WindowButtons = value); }
    }

    public string FinderWindowTransparencyText => $"{FinderWindowTransparency:0}%";
    public string FinderSidebarTransparencyText => $"{FinderSidebarTransparency:0}%";
    public bool FinderTransparencyEnabled => !_finder.ReduceTransparency;

    public ReactiveCommand<Unit, Unit> ResetFinderCommand { get; }

    void ChangeFinder(Action<FinderAppearance> change)
    {
        change(_finder);
        _finder = _finder.Normalised();
        FinderTheme.Apply(_finder);
        RaiseFinder();
        UpdateDirtyState();
    }

    void RaiseFinder()
    {
        _finderSyncing = true;
        try
        {
            foreach (var name in new[]
                     {
                         nameof(FinderThemeChoice), nameof(SelectedFinderAccent),
                         nameof(FinderWindowTransparency), nameof(FinderSidebarTransparency),
                         nameof(FinderReduceTransparency), nameof(FinderWindowButtons),
                         nameof(FinderWindowTransparencyText), nameof(FinderSidebarTransparencyText),
                         nameof(FinderTransparencyEnabled),
                     })
                this.RaisePropertyChanged(name);
        }
        finally
        {
            _finderSyncing = false;
        }
    }

    public IReadOnlyList<FontDefinition> Fonts => ThemeCatalog.Fonts;

    FontDefinition _selectedFont;
    public FontDefinition SelectedFont
    {
        get => _selectedFont;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedFont, value);
            if (value != null)
            {
                ThemeManager.ApplyFont(value);
            }
            UpdateDirtyState();
        }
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

    bool _isDirty;
    public bool IsDirty
    {
        get => _isDirty;
        private set => this.RaiseAndSetIfChanged(ref _isDirty, value);
    }

    public string VersionText { get; }

    // ---- Hisashi menubar ----

    bool _hisashiMenubar;
    /// <summary>
    /// Applies the moment it is toggled rather than on Save: it switches a live
    /// connection off and on, so there is no pending value to revert.
    /// </summary>
    public bool HisashiMenubar
    {
        get => _hisashiMenubar;
        set
        {
            this.RaiseAndSetIfChanged(ref _hisashiMenubar, value);
            _services.Settings.HisashiMenubar = value;
            HisashiMenubarChanged?.Invoke(value);
        }
    }

    /// <summary>Set by the app so the toggle reaches the live hoswl client.</summary>
    public Action<bool>? HisashiMenubarChanged { get; set; }

    // ---- Big Picture look ----
    //
    // Saved the moment it is picked, like the menubar toggle: it only decides how
    // Big Picture draws itself the next time it opens, so there is nothing to revert.

    Views.BigPictureStyle BigPictureStyle => Views.BigPictureStyle.Find(_services.Settings.BigPictureTheme);

    public bool BigPictureIsPlayStation
    {
        get => BigPictureStyle == Views.BigPictureStyle.PlayStation;
        set { if (value) PickBigPicture(Views.BigPictureStyle.PlayStationKey); }
    }

    public bool BigPictureIsXbox360
    {
        get => BigPictureStyle == Views.BigPictureStyle.Xbox360;
        set { if (value) PickBigPicture(Views.BigPictureStyle.Xbox360Key); }
    }

    public bool BigPictureIsPlayStation3
    {
        get => BigPictureStyle == Views.BigPictureStyle.PlayStation3;
        set { if (value) PickBigPicture(Views.BigPictureStyle.PlayStation3Key); }
    }

    // Which buttons the hints name; saved at once, like the look.

    public bool ControllerIsXbox
    {
        get => Views.ControllerScheme.Find(_services.Settings.ControllerScheme) == Views.ControllerScheme.Xbox;
        set { if (value) PickController(Views.ControllerScheme.XboxKey); }
    }

    public bool ControllerIsPlayStation
    {
        get => Views.ControllerScheme.Find(_services.Settings.ControllerScheme) == Views.ControllerScheme.PlayStation;
        set { if (value) PickController(Views.ControllerScheme.PlayStationKey); }
    }

    void PickController(string key)
    {
        _services.Settings.ControllerScheme = key;
        this.RaisePropertyChanged(nameof(ControllerIsXbox));
        this.RaisePropertyChanged(nameof(ControllerIsPlayStation));
    }

    void PickBigPicture(string key)
    {
        if (BigPictureStyle.Key == key) return;
        _services.Settings.BigPictureTheme = key;
        this.RaisePropertyChanged(nameof(BigPictureIsPlayStation));
        this.RaisePropertyChanged(nameof(BigPictureIsXbox360));
        this.RaisePropertyChanged(nameof(BigPictureIsPlayStation3));
    }

    // ---- local data location ----

    public string DataDirectory => _services.DataDir;
    public string DbFilePath => _services.Db.DbPath;

    string _storageSummary = "";
    public string StorageSummary
    {
        get => _storageSummary;
        private set => this.RaiseAndSetIfChanged(ref _storageSummary, value);
    }

    string _lastLibraryScanText = "";
    public string LastLibraryScanText
    {
        get => _lastLibraryScanText;
        private set => this.RaiseAndSetIfChanged(ref _lastLibraryScanText, value);
    }

    string _lastScoreSyncText = "";
    public string LastScoreSyncText
    {
        get => _lastScoreSyncText;
        private set => this.RaiseAndSetIfChanged(ref _lastScoreSyncText, value);
    }

    public ReactiveCommand<Unit, Unit> SaveCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelCommand { get; }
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
    public ReactiveCommand<Unit, Unit> TestRawgKeyCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenRawgKeyPageCommand { get; }
    public ReactiveCommand<Unit, Unit> OpenDataFolderCommand { get; }
    public ReactiveCommand<Unit, Unit> CopyDataPathCommand { get; }
    public ReactiveCommand<Unit, Unit> ClearScoreCacheCommand { get; }

    /// <summary>The Guides page, for the vault's place and the picture format shown here.</summary>
    public GuidesViewModel? Guides { get; set; }

    public SettingsViewModel(AppServices services, Func<Task> refreshLibrary)
    {
        _services = services;
        _refreshLibrary = refreshLibrary;

        _savedItadKey = services.Settings.ItadKey ?? "";
        _savedRawgKey = services.Settings.RawgKey ?? "";
        _savedSteamApiKey = services.Settings.SteamApiKey ?? "";
        _savedSteamId = services.Settings.SteamId ?? "";
        _savedCountryCode = services.Settings.Country;
        _savedThemeKey = services.Settings.Theme;
        _savedFontKey = services.Settings.Font;
        _savedGlass = GlassAppearance.Load(services.Settings.Get);
        _savedFinder = FinderAppearance.Load(services.Settings.Get);
        _finder = _savedFinder.Clone();
        _glass = _savedGlass.Clone();

        _itadKey = _savedItadKey;
        _rawgKey = _savedRawgKey;
        _steamApiKey = _savedSteamApiKey;
        _steamId = _savedSteamId;
        _selectedCountry = Countries.Find(_savedCountryCode);
        _selectedTheme = ThemeCatalog.FindTheme(_savedThemeKey);
        _selectedFont = ThemeCatalog.FindFont(_savedFontKey);

        _hisashiMenubar = services.Settings.HisashiMenubar;

        _gogStatus = services.Settings.GogRefreshToken != null ? "Connected" : "Not connected";
        _epicStatus = services.Settings.EpicRefreshToken != null ? "Connected" : "Not connected";

        var version = typeof(SettingsViewModel).Assembly.GetName().Version;
        VersionText = $"Cogas v{version?.ToString(3) ?? "dev"}";

        // The saved theme and font are applied by App.BootAsync, before the window
        // has any content to repaint; Save and Revert apply their own.

        SaveCommand = ReactiveCommand.Create(Save);
        ResetFinderCommand = ReactiveCommand.Create(() =>
        {
            _finder = new FinderAppearance();
            ChangeFinder(_ => { });
        });
        ResetGlassCommand = ReactiveCommand.Create(() =>
        {
            _glass = new GlassAppearance();
            ChangeGlass(_ => { });
        });
        CancelCommand = ReactiveCommand.Create(Revert);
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
        TestRawgKeyCommand = ReactiveCommand.CreateFromTask(TestRawgKeyAsync);
        OpenRawgKeyPageCommand = ReactiveCommand.Create(() => Launcher.OpenUrl("https://rawg.io/apidocs"));
        OpenDataFolderCommand = ReactiveCommand.Create(OpenDataFolder);
        CopyDataPathCommand = ReactiveCommand.CreateFromTask(CopyDataPathAsync);
        ClearScoreCacheCommand = ReactiveCommand.Create(ClearScoreCache);

        // Deliberately not measuring the cache here: it walks every file in the
        // cover folder, and this constructor runs on the launch path. Navigate()
        // refreshes the summary when the page is actually opened.
        RefreshTimestamps();
    }

    // ---- local data ----

    /// <summary>
    /// Measures the database and the cover cache. The cache can hold thousands of
    /// files, so the walk happens on a worker thread and the summary fills in a
    /// moment after the page opens rather than holding it up.
    /// </summary>
    public void RefreshStorageSummary()
    {
        RefreshTimestamps();
        StorageSummary = "Measuring...";
        _ = MeasureStorageAsync();
    }

    async Task MeasureStorageAsync()
    {
        try
        {
            var dbPath = DbFilePath;
            var coverPath = _services.CoverDir;
            StorageSummary = await Task.Run(() =>
            {
                var db = new FileInfo(dbPath);
                var dbSize = db.Exists ? db.Length : 0;
                long coverSize = 0;
                var covers = 0;
                var coverDir = new DirectoryInfo(coverPath);
                if (coverDir.Exists)
                {
                    foreach (var f in coverDir.EnumerateFiles())
                    {
                        coverSize += f.Length;
                        covers++;
                    }
                }
                return $"Database {Size(dbSize)}  ·  {covers} cached covers ({Size(coverSize)})";
            });
        }
        catch (Exception ex)
        {
            StorageSummary = "Could not measure the cache: " + ex.Message;
        }
    }

    /// <summary>The two "last done" lines, which cost nothing to work out.</summary>
    void RefreshTimestamps()
    {
        LastLibraryScanText = RelativeTime.DescribeWithExact(
            _services.Settings.LastLibraryScanUtc, "not scanned yet");
        LastScoreSyncText = RelativeTime.DescribeWithExact(
            _services.Settings.LastScoreSyncUtc, "not fetched yet");
    }

    static string Size(long bytes) => bytes switch
    {
        >= 1073741824 => $"{bytes / 1073741824.0:0.0} GB",
        >= 1048576 => $"{bytes / 1048576.0:0.0} MB",
        >= 1024 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes} bytes",
    };

    void OpenDataFolder()
    {
        try
        {
            Launcher.OpenFolder(File.Exists(DbFilePath) ? DbFilePath : DataDirectory);
            Status = "Opened the Cogas data folder.";
        }
        catch (Exception ex) { Status = "Could not open the folder: " + ex.Message; }
    }

    async Task CopyDataPathAsync()
    {
        var clipboard = Avalonia.Application.Current?.ApplicationLifetime
            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow?.Clipboard
            : null;
        if (clipboard == null)
        {
            Status = "Clipboard is unavailable.";
            return;
        }
        await clipboard.SetTextAsync(DataDirectory);
        Status = "Data folder path copied to the clipboard.";
    }

    void ClearScoreCache()
    {
        _services.Db.ReviewClear();
        RefreshStorageSummary();
        Status = "Score cache cleared — scores refetch on the next rescan.";
    }

    async Task TestRawgKeyAsync()
    {
        try
        {
            Busy = true;
            Save();
            if (string.IsNullOrWhiteSpace(RawgKey))
            {
                Status = "Enter a RAWG key first, or leave it empty to use Steam scores only.";
                return;
            }
            Status = "Testing the RAWG key...";
            Status = await _services.Reviews.TestRawgKeyAsync(RawgKey.Trim());
        }
        catch (Exception ex) { Status = "RAWG key test failed: " + ex.Message; }
        finally { Busy = false; }
    }

    void UpdateDirtyState()
    {
        IsDirty = (ItadKey ?? "") != _savedItadKey ||
                  (RawgKey ?? "") != _savedRawgKey ||
                  (SteamApiKey ?? "") != _savedSteamApiKey ||
                  (SteamId ?? "") != _savedSteamId ||
                  (SelectedCountry?.Code ?? "") != _savedCountryCode ||
                  (SelectedTheme?.Key ?? "") != _savedThemeKey ||
                  (SelectedFont?.Key ?? "") != _savedFontKey ||
                  !_glass.Same(_savedGlass) ||
                  !_finder.Same(_savedFinder);
    }

    public void Save()
    {
        _services.Settings.ItadKey = ItadKey.Trim();
        _services.Settings.RawgKey = RawgKey.Trim();
        _services.Settings.SteamApiKey = SteamApiKey.Trim();
        _services.Settings.SteamId = SteamId.Trim();
        _services.Settings.Country = SelectedCountry.Code;
        _services.Settings.Theme = SelectedTheme?.Key ?? "default";
        _services.Settings.Font = SelectedFont?.Key ?? "neo-grotesque";
        _glass.Save(_services.Settings.Set);
        _savedGlass = _glass.Clone();
        _finder.Save(_services.Settings.Set);
        _savedFinder = _finder.Clone();
        AppearanceFile.Write(Path.Combine(_services.DataDir, AppearanceFile.FileName), _services.Settings.Get);

        _savedItadKey = _services.Settings.ItadKey ?? "";
        _savedRawgKey = _services.Settings.RawgKey ?? "";
        _savedSteamApiKey = _services.Settings.SteamApiKey ?? "";
        _savedSteamId = _services.Settings.SteamId ?? "";
        _savedCountryCode = _services.Settings.Country;
        _savedThemeKey = _services.Settings.Theme;
        _savedFontKey = _services.Settings.Font;

        if (SelectedTheme != null) ThemeManager.ApplyTheme(SelectedTheme);
        if (SelectedFont != null) ThemeManager.ApplyFont(SelectedFont);
        this.RaisePropertyChanged(nameof(IsGlassSelected));
        this.RaisePropertyChanged(nameof(IsFinderSelected));

        IsDirty = false;
        Status = "Settings saved successfully.";
    }

    public void Revert()
    {
        ItadKey = _savedItadKey;
        RawgKey = _savedRawgKey;
        SteamApiKey = _savedSteamApiKey;
        SteamId = _savedSteamId;
        SelectedCountry = Countries.Find(_savedCountryCode);
        // The glass goes back first, so a theme applied below draws the saved one.
        _glass = _savedGlass.Clone();
        GlassTheme.Set(_glass);
        RaiseGlass();
        _finder = _savedFinder.Clone();
        FinderTheme.Set(_finder);
        RaiseFinder();
        SelectedTheme = ThemeCatalog.FindTheme(_savedThemeKey);
        SelectedFont = ThemeCatalog.FindFont(_savedFontKey);

        ThemeManager.ApplyTheme(SelectedTheme);
        ThemeManager.ApplyFont(SelectedFont);

        IsDirty = false;
        Status = "Unsaved changes discarded.";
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

/// <summary>One of Atelier's tint presets, as the Settings page shows it.</summary>
public sealed record GlassTintOption(string Name, Avalonia.Media.Color Color)
{
    public Avalonia.Media.IBrush Brush { get; } = new Avalonia.Media.SolidColorBrush(Color);
}
