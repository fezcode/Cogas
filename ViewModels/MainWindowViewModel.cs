using Avalonia.Media;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class NavItem
{
    public required string Icon { get; init; }
    public required string Name { get; init; }
    public required ViewModelBase Vm { get; init; }
}

public sealed class MainWindowViewModel : ViewModelBase
{
    public LibraryViewModel Library { get; }
    public StoreViewModel Store { get; }
    public DealsViewModel Deals { get; }
    public WishlistViewModel Wishlist { get; }
    public SettingsViewModel Settings { get; }

    public List<NavItem> NavItems { get; }

    /// <summary>The seven-store spectrum under the wordmark — Cogas's signature.</summary>
    public List<SolidColorBrush> SpectrumBrushes { get; } = Enum.GetValues<GameSource>()
        .Select(s => new SolidColorBrush(Color.Parse(s.DotColor())))
        .ToList();

    public string VersionText { get; }

    NavItem _selectedNav;
    public NavItem SelectedNav
    {
        get => _selectedNav;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedNav, value);
            if (value != null) Navigate(value.Vm);
        }
    }

    ViewModelBase _current;
    public ViewModelBase Current
    {
        get => _current;
        private set => this.RaiseAndSetIfChanged(ref _current, value);
    }

    public MainWindowViewModel(AppServices services)
    {
        Library = new LibraryViewModel(services);
        Store = new StoreViewModel(services, GoToSettings);
        Deals = new DealsViewModel(services, GoToSettings);
        Wishlist = new WishlistViewModel(services);
        Settings = new SettingsViewModel(services, () => Library.RescanAsync());

        // Segoe Fluent Icons glyphs (ship with Windows 10/11).
        NavItems = new List<NavItem>
        {
            new() { Icon = "\uE8F1", Name = "Library", Vm = Library },
            new() { Icon = "\uE719", Name = "Store", Vm = Store },
            new() { Icon = "\uE8EC", Name = "Deals", Vm = Deals },
            new() { Icon = "\uE734", Name = "Wishlist", Vm = Wishlist },
            new() { Icon = "\uE713", Name = "Settings", Vm = Settings },
        };
        _selectedNav = NavItems[0];
        _current = Library;

        var version = typeof(MainWindowViewModel).Assembly.GetName().Version;
        VersionText = $"v{version?.ToString(3) ?? "dev"}";

        _ = Library.RescanAsync(); // initial scan; errors land in the status bar
    }

    public void GoToSettings() => SelectedNav = NavItems.First(n => n.Vm == Settings);

    void Navigate(ViewModelBase vm)
    {
        Current = vm;
        if (vm == Store) Store.RefreshKeyState();
        if (vm == Deals)
        {
            Deals.RefreshKeyState();
            _ = Deals.EnsureLoadedAsync();
        }
        if (vm == Wishlist) Wishlist.Load();
    }
}
