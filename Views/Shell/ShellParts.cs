using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace Cogas.Views.Shell;

// The structural pieces of the main window. Each is deliberately empty: what it
// looks like, and how its content is arranged, comes from a template chosen by the
// window's chrome class (see ClassicChrome.axaml). A part with no template for the
// class in force draws nothing, which is how a missing chrome style shows itself.

/// <summary>Whatever the window paints behind everything else.</summary>
public sealed class WindowBackdrop : TemplatedControl
{
}

/// <summary>The container the sidebar's content sits in.</summary>
public sealed class SidebarFrame : ContentControl
{
}

/// <summary>The container the bar and the current page sit in.</summary>
public sealed class ContentFrame : ContentControl
{
}

/// <summary>
/// The bar above the page: where the user is, what the app is doing, and the
/// window buttons. The three are separate slots so a chrome style can arrange
/// them its own way. A press on the bar itself bubbles up as an ordinary
/// PointerPressed, which the window turns into a drag.
/// </summary>
public sealed class ShellBar : TemplatedControl
{
    public static readonly StyledProperty<object?> LeadProperty =
        AvaloniaProperty.Register<ShellBar, object?>(nameof(Lead));

    public static readonly StyledProperty<object?> StatusProperty =
        AvaloniaProperty.Register<ShellBar, object?>(nameof(Status));

    public static readonly StyledProperty<object?> ButtonsProperty =
        AvaloniaProperty.Register<ShellBar, object?>(nameof(Buttons));

    /// <summary>Where the user is: the breadcrumb.</summary>
    public object? Lead { get => GetValue(LeadProperty); set => SetValue(LeadProperty, value); }

    /// <summary>What the app is doing: the sync indicator.</summary>
    public object? Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }

    /// <summary>The window buttons.</summary>
    public object? Buttons { get => GetValue(ButtonsProperty); set => SetValue(ButtonsProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        // The slots are this control's logical children, so what is put in them
        // inherits the window's DataContext and resources like any other content.
        if (change.Property == LeadProperty || change.Property == StatusProperty ||
            change.Property == ButtonsProperty)
        {
            if (change.OldValue is ILogical old) LogicalChildren.Remove(old);
            if (change.NewValue is ILogical added) LogicalChildren.Add(added);
        }
    }
}

/// <summary>
/// Minimise, maximise and close. The template supplies the buttons, named
/// PART_Minimize, PART_Maximize and PART_Close; this turns their clicks into
/// requests the window acts on.
/// </summary>
public sealed class WindowButtons : TemplatedControl
{
    public static readonly StyledProperty<bool> IsWindowActiveProperty =
        AvaloniaProperty.Register<WindowButtons, bool>(nameof(IsWindowActive), true);

    /// <summary>Whether the window is in front; some styles dim the buttons when it is not.</summary>
    public bool IsWindowActive
    {
        get => GetValue(IsWindowActiveProperty);
        set => SetValue(IsWindowActiveProperty, value);
    }

    public event EventHandler? MinimizeRequested;
    public event EventHandler? MaximizeRequested;
    public event EventHandler? CloseRequested;

    Button? _minimize, _maximize, _close;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        // A chrome switch re-applies the template; the old buttons must let go.
        if (_minimize != null) _minimize.Click -= OnMinimize;
        if (_maximize != null) _maximize.Click -= OnMaximize;
        if (_close != null) _close.Click -= OnClose;

        _minimize = e.NameScope.Find<Button>("PART_Minimize");
        _maximize = e.NameScope.Find<Button>("PART_Maximize");
        _close = e.NameScope.Find<Button>("PART_Close");

        if (_minimize != null) _minimize.Click += OnMinimize;
        if (_maximize != null) _maximize.Click += OnMaximize;
        if (_close != null) _close.Click += OnClose;
    }

    // A set of buttons nobody listens to (one a chrome template placed itself)
    // acts on its own window.
    void OnMinimize(object? sender, RoutedEventArgs e)
    {
        if (MinimizeRequested != null) MinimizeRequested(this, EventArgs.Empty);
        else if (_window != null) _window.WindowState = WindowState.Minimized;
    }

    void OnMaximize(object? sender, RoutedEventArgs e)
    {
        if (MaximizeRequested != null) MaximizeRequested(this, EventArgs.Empty);
        else if (_window != null)
            _window.WindowState = _window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    void OnClose(object? sender, RoutedEventArgs e)
    {
        if (CloseRequested != null) CloseRequested(this, EventArgs.Empty);
        else _window?.Close();
    }

    Window? _window;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this) as Window;
        if (_window == null) return;
        _window.Activated += OnWindowActivated;
        _window.Deactivated += OnWindowDeactivated;
        IsWindowActive = _window.IsActive;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (_window == null) return;
        _window.Activated -= OnWindowActivated;
        _window.Deactivated -= OnWindowDeactivated;
        _window = null;
    }

    // Which event fired is the answer: Activated is raised before the window's
    // own IsActive turns true, so reading that here would always say no.
    void OnWindowActivated(object? sender, EventArgs e) => IsWindowActive = true;
    void OnWindowDeactivated(object? sender, EventArgs e) => IsWindowActive = false;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsWindowActiveProperty)
            PseudoClasses.Set(":inactive", !IsWindowActive);
    }
}

/// <summary>
/// The band at the top of a page that holds its title and commands. Each page
/// supplies the content and padding; the chrome style supplies the band.
/// </summary>
public sealed class PageHeader : ContentControl
{
}

/// <summary>The status band at the foot of a page.</summary>
public sealed class PageFooter : ContentControl
{
}

/// <summary>
/// What a dialog window paints behind its content. Most styles leave the window's
/// own background to do that, so this has no template of its own.
/// </summary>
public sealed class DialogBackdrop : TemplatedControl
{
}
