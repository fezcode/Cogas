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
        Store = new StoreViewModel(services);
        Deals = new DealsViewModel(services);
        Wishlist = new WishlistViewModel(services);
        Settings = new SettingsViewModel(services, () => Library.RescanAsync());

        NavItems = new List<NavItem>
        {
            new() { Icon = "🎮", Name = "Library", Vm = Library },
            new() { Icon = "🛒", Name = "Store", Vm = Store },
            new() { Icon = "🏷", Name = "Deals", Vm = Deals },
            new() { Icon = "⭐", Name = "Wishlist", Vm = Wishlist },
            new() { Icon = "⚙", Name = "Settings", Vm = Settings },
        };
        _selectedNav = NavItems[0];
        _current = Library;

        _ = Library.RescanAsync(); // initial scan; errors land in the status bar
    }

    void Navigate(ViewModelBase vm)
    {
        Current = vm;
        if (vm == Deals) _ = Deals.EnsureLoadedAsync();
        if (vm == Wishlist) Wishlist.Load();
    }
}
