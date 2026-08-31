using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Cogas.Services;
using Cogas.ViewModels;
using Cogas.Views;
using ReactiveUI;

namespace Cogas;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new AppServices();
            var vm = new MainWindowViewModel(services);
            desktop.MainWindow = new MainWindow { DataContext = vm };

            StartHisashiMenu(desktop, services, vm);
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Publishes Cogas's menus to the Hisashi menubar over the hoswl pipe. Entirely
    /// optional and entirely quiet: if Hisashi is not running the client retries in
    /// the background and nothing else in the app notices.
    /// </summary>
    static void StartHisashiMenu(
        IClassicDesktopStyleApplicationLifetime desktop, AppServices services, MainWindowViewModel vm)
    {
        try
        {
            var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "dev";
            var menu = new HisashiMenu(vm, services.Settings, version);
            vm.Settings.HisashiMenubarChanged = menu.SetEnabled;

            // The tree carries checkmarks for the current page, so it has to follow
            // the navigation rather than being sent once at startup.
            vm.WhenAnyValue(x => x.SelectedNav).Subscribe(_ => menu.Refresh());

            menu.Start();
            desktop.ShutdownRequested += (_, _) => menu.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // A menubar Cogas could not offer is not a reason to fail startup.
        }
    }
}
