using Avalonia;
using Avalonia.Controls;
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
            // The one disk read allowed before the window: a small file holding
            // the saved look, so a glass or acrylic theme is worn from the first
            // frame instead of flashing the built-in one.
            StartupTrace.Time("Appearance file", () =>
            {
                if (AppearanceFile.Read(AppearanceFile.DefaultPath) is not { } saved) return;
                GlassTheme.Set(GlassAppearance.Load(saved));
                FinderTheme.Set(FinderAppearance.Load(saved));
                ThemeManager.ApplyTheme(ThemeCatalog.FindTheme(Program.Options.Theme ?? saved("theme")));
                ThemeManager.ApplyFont(ThemeCatalog.FindFont(saved("font")));
            });

            var window = new MainWindow();
            window.ShowStartupStatus(status);
            desktop.MainWindow = window;

            // --big-picture: the library window is not what the user asked to see,
            // so it starts minimised and Big Picture is opened over it once the
            // library is ready (see BootAsync).
            if (Program.Options.BigPicture)
                window.WindowState = WindowState.Minimized;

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
                GlassTheme.Set(GlassAppearance.Load(services.Settings.Get));
                FinderTheme.Set(FinderAppearance.Load(services.Settings.Get));
                // --theme dresses this run only; the saved choice is not touched.
                ThemeManager.ApplyTheme(ThemeCatalog.FindTheme(
                    Program.Options.Theme ?? services.Settings.Theme));
                ThemeManager.ApplyFont(ThemeCatalog.FindFont(services.Settings.Font));
            });
            // Kept in step with the database, so the next start can dress the
            // window before the database is open.
            _ = Task.Run(() => AppearanceFile.Write(
                Path.Combine(services.DataDir, AppearanceFile.FileName), services.Settings.Get));

            status.Begin("Preparing the interface");
            await YieldFrame();

            var vm = StartupTrace.Time(
                "new MainWindowViewModel() [ui]", () => new MainWindowViewModel(services, status));

            // Assigning the context is what parses and lays out the library view, so
            // it gets its own frame too rather than stalling mid-phase.
            StartupTrace.Time("attach DataContext (parses LibraryView) [ui]",
                () => window.DataContext = vm);

            StartHisashiMenu(desktop, services, vm);

            // --page: an unknown name leaves Library selected.
            if (Program.Options.Page is { } page &&
                vm.NavItems.FirstOrDefault(n =>
                    string.Equals(n.Name, page, StringComparison.OrdinalIgnoreCase)) is { } nav)
                vm.SelectedNav = nav;

            await vm.Library.RescanAsync();
            if (Program.Options.BigPicture)
            {
                // A scan that failed leaves its reason on the startup overlay; show
                // that rather than hiding it behind an empty Big Picture.
                if (status.Failed) window.WindowState = WindowState.Normal;
                else OpenBigPictureOnLaunch(window, vm);
            }
            StartupTrace.Mark("boot complete");
            StartupTrace.Flush(services.DataDir);
        }
        catch (Exception ex)
        {
            // A launch that could not finish still leaves a usable window; the
            // overlay stays behind to say what went wrong.
            status.Fail(ex.Message);
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;
        }
    }

    /// <summary>
    /// Opens Big Picture through the same path F11 uses. The library window is
    /// restored first, in the same dispatcher turn, so Big Picture picks the monitor
    /// Cogas is on and covers it; closing Big Picture then leaves the normal Cogas
    /// window behind, exactly as F11 followed by exit does.
    /// </summary>
    static void OpenBigPictureOnLaunch(MainWindow window, MainWindowViewModel vm)
    {
        try
        {
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;
            vm.Library.OpenBigPicture();
            StartupTrace.Mark("big picture opened (--big-picture)");
        }
        catch (Exception ex)
        {
            // The library window is already back on screen; that is a usable launch.
            StartupTrace.Mark("big picture on launch failed: " + ex);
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
