using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using Cogas.ViewModels;
using Cogas.Views;
using ReactiveUI;

namespace Cogas;

public partial class App : Application
{
    public override void Initialize()
    {
        StartupTrace.Mark("App.Initialize enter");
        AvaloniaXamlLoader.Load(this);
        StartupTrace.Mark("App.axaml loaded");
    }

    /// <summary>
    /// Puts the window on screen first and builds everything behind it afterwards.
    /// Nothing here may touch the disk or the database: the window cannot paint
    /// until this returns, so every millisecond spent is a millisecond of frozen
    /// app. The real work happens in <see cref="BootAsync"/>.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        StartupTrace.Mark("OnFrameworkInitializationCompleted enter");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var status = new StartupStatus();

            // The DataContext is deliberately left null. The content area resolves
            // its view from the view model, so an empty one keeps LibraryView's XAML
            // — the largest file in the project — off the pre-window path; it is
            // parsed later, while the startup overlay is up.
            var window = new MainWindow();
            window.ShowStartupStatus(status);
            desktop.MainWindow = window;

            _ = BootAsync(desktop, window, status);
        }
        StartupTrace.Mark("OnFrameworkInitializationCompleted exit");
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Opens the database, builds the view models and runs the first library scan,
    /// reporting each phase to <paramref name="status"/> as it goes. Only the steps
    /// that must touch Avalonia run on the UI thread, and each yields a frame first
    /// so the overlay keeps painting.
    /// </summary>
    static async Task BootAsync(
        IClassicDesktopStyleApplicationLifetime desktop, MainWindow window, StartupStatus status)
    {
        try
        {
            status.Begin("Opening your library");
            var services = await Task.Run(() =>
                StartupTrace.Time("new AppServices() [background]", () => new AppServices()));

            // The window is already on screen wearing App.axaml's built-in palette,
            // so the saved theme has to land before any content is revealed.
            StartupTrace.Time("ApplyTheme", () =>
            {
                ThemeManager.ApplyTheme(ThemeCatalog.FindTheme(services.Settings.Theme));
                ThemeManager.ApplyFont(ThemeCatalog.FindFont(services.Settings.Font));
            });

            status.Begin("Preparing the interface");
            await YieldFrame();

            var vm = StartupTrace.Time(
                "new MainWindowViewModel() [ui]", () => new MainWindowViewModel(services, status));

            // Assigning the context is what parses and lays out the library view, so
            // it gets its own frame too rather than stalling mid-phase.
            StartupTrace.Time("attach DataContext (parses LibraryView) [ui]",
                () => window.DataContext = vm);

            StartHisashiMenu(desktop, services, vm);

            await vm.Library.RescanAsync();
            StartupTrace.Mark("boot complete");
            StartupTrace.Flush(services.DataDir);
        }
        catch (Exception ex)
        {
            // A launch that could not finish still leaves a usable window; the
            // overlay stays behind to say what went wrong.
            status.Fail(ex.Message);
        }
    }

    /// <summary>
    /// Lets the dispatcher render one frame before continuing, so the phase the
    /// overlay is about to show is actually on screen before the work starts.
    /// </summary>
    static Task YieldFrame() =>
        Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background).GetTask();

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
