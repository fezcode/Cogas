using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using Cogas.ViewModels;

namespace Cogas.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Cogas.Services.ChromeHost.Attach(this);
        WindowMaterial.Attach(this);
        ChromeHost.Changed += SyncWindowButtons;
        Closed += (_, _) => ChromeHost.Changed -= SyncWindowButtons;
        SyncWindowButtons();

        // Windows adds an ~8px off-screen border when maximized in extended client area mode.
        // Adjusting margin when maximized ensures edges and padding are pixel-perfect.
        this.GetObservable(WindowStateProperty).Subscribe(state =>
        {
            var root = this.FindControl<Grid>("RootGrid");
            if (root != null)
            {
                root.Margin = state == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
            }
        });

        // The view model is attached after the constructor runs, so the remembered
        // sidebar width has to be applied when it arrives rather than here.
        DataContextChanged += (_, _) => ApplySidebarWidth();

        // A controller's Start button opens Big Picture from here, so the couch
        // never needs the keyboard to get there. Polled only while this window is
        // in front; Big Picture reads the pad itself once it is open.
        _padTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Input, (_, _) => PollPad());
        Activated += (_, _) => _padTimer.Start();
        Deactivated += (_, _) =>
        {
            _padTimer.Stop();
            _padPrevious = PadButton.None;
        };
    }

    // Classic draws its own window buttons; Glass, like Atelier, leaves them to
    // the system, which needs the window's own title bar back.
    void SyncWindowButtons()
    {
        bool system = ChromeHost.Current == ChromeStyle.Glass;
        ExtendClientAreaChromeHints = system
            ? Avalonia.Platform.ExtendClientAreaChromeHints.Default
            : Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = system ? -1 : 0;
    }

    // Under Glass and Binder the top of the sidebar is part of the title bar.
    void OnSidebarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Glass: the 40px strip. Binder: the 44px button slot, inside an 8px margin.
        double strip = ChromeHost.Current switch
        {
            ChromeStyle.Glass => 40,
            ChromeStyle.Finder => 52,
            _ => 0,
        };
        if (sender is Control sidebar && e.GetPosition(sidebar).Y <= strip)
            OnTitleBarPointerPressed(sender, e);
    }

    readonly XInputPad _pad = new();
    readonly System.Diagnostics.Stopwatch _padClock = System.Diagnostics.Stopwatch.StartNew();
    readonly DispatcherTimer _padTimer;
    PadButton _padPrevious;

    void PollPad()
    {
        _pad.TryRead(_padClock.Elapsed, out var buttons, out _, out _);
        var pressed = buttons & ~_padPrevious;
        _padPrevious = buttons;
        if (pressed.HasFlag(PadButton.Start) && DataContext is MainWindowViewModel vm)
            vm.Library.OpenBigPicture();
    }

    /// <summary>
    /// Points the startup overlay at the shared status object. The window's own
    /// DataContext stays empty until the view models are built, so the overlay
    /// cannot inherit it and is given its own.
    /// </summary>
    public void ShowStartupStatus(Cogas.Services.StartupStatus status) =>
        StartupOverlay.DataContext = status;

    ColumnDefinition? SidebarColumn =>
        this.FindControl<Grid>("RootGrid") is { ColumnDefinitions.Count: > 0 } root
            ? root.ColumnDefinitions[0]
            : null;

    /// <summary>Sizes the sidebar column from settings and hands the splitter its bounds.</summary>
    private void ApplySidebarWidth()
    {
        if (DataContext is not MainWindowViewModel vm || SidebarColumn is not { } column) return;

        column.MinWidth = MainWindowViewModel.SidebarMinWidth;
        column.MaxWidth = MainWindowViewModel.SidebarMaxWidth;
        column.Width = new GridLength(vm.SidebarWidth, GridUnitType.Pixel);
    }

    /// <summary>Remembers where the drag left the sidebar. The splitter writes an
    /// absolute width into the column, which is the value worth keeping.</summary>
    private void OnSidebarResized(object? sender, VectorEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || SidebarColumn is not { } column) return;
        if (!column.Width.IsAbsolute) return;

        vm.SidebarWidth = column.Width.Value;
        // The view model clamps; if it disagreed with the drag, the column follows it.
        if (Math.Abs(vm.SidebarWidth - column.Width.Value) > 0.5)
            column.Width = new GridLength(vm.SidebarWidth, GridUnitType.Pixel);
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnMinimizeRequested(object? sender, EventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRequested(object? sender, EventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    /// <summary>A spectrum stripe filters the library to that platform.</summary>
    private void OnSpectrumStripePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (sender is Control { DataContext: ViewModels.PlatformSwatchViewModel swatch } &&
            DataContext is ViewModels.MainWindowViewModel vm)
        {
            vm.FilterByPlatformCommand.Execute(swatch).Subscribe();
            e.Handled = true;
        }
    }

    /// <summary>Clicking the dimmed backdrop closes About; clicks on the card itself do not.</summary>
    private void OnAboutScrimPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, sender)) return;
        if (DataContext is ViewModels.MainWindowViewModel vm) vm.CloseAboutCommand.Execute().Subscribe();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F11 && DataContext is ViewModels.MainWindowViewModel main)
        {
            main.Library.OpenBigPicture();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && DataContext is ViewModels.MainWindowViewModel { ShowAbout: true } vm)
        {
            vm.CloseAboutCommand.Execute().Subscribe();
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }
}
