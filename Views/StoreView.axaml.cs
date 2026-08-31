using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Cogas.ViewModels;

namespace Cogas.Views;

public partial class StoreView : UserControl
{
    public StoreView()
    {
        InitializeComponent();

        // Button marks PointerPressed and PointerReleased handled in its own class
        // handler, and those run before anything attached in XAML — so a handler
        // declared on the button never saw the press and the drag could never arm.
        // Tunnelling on the strip gets first look, before the buttons handle it.
        TabStrip.AddHandler(PointerPressedEvent, OnTabPointerPressed, RoutingStrategies.Tunnel);
        TabStrip.AddHandler(PointerMovedEvent, OnTabPointerMoved, RoutingStrategies.Tunnel);
        TabStrip.AddHandler(PointerReleasedEvent, OnTabPointerReleased, RoutingStrategies.Tunnel);
    }

    // Backspace in the empty input eats the most recent tag pill, so the pills
    // delete like text even though they are not text.
    void OnSteamSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Back || sender is not TextBox box || !string.IsNullOrEmpty(box.Text)) return;
        (DataContext as StoreViewModel)?.Steam.RemoveLastTag();
        e.Handled = true;
    }

    // ---- dragging the switcher into a different order ----
    //
    // Pointer handling rather than the drag-and-drop API: the strip is two or three
    // buttons wide, so there is nothing to drop onto and no cross-control transfer to
    // manage. Holding a segment and moving sideways past the midpoint of its
    // neighbour swaps the two, which is what a drag of that size should feel like.
    // The Button keeps its Command, so a press that never moves still selects.

    StoreTabViewModel? _dragging;
    Point _dragOrigin;
    bool _dragMoved;

    /// <summary>Below this a press is a click, above it a drag. In device pixels.</summary>
    const double DragThreshold = 4;

    void OnTabPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (TabUnder(e.Source as Visual) is not { } tab) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        _dragging = tab;
        _dragOrigin = e.GetPosition(TabStrip);
        _dragMoved = false;
    }

    void OnTabPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragging == null || DataContext is not StoreViewModel vm) return;

        var at = e.GetPosition(TabStrip);
        if (!_dragMoved && Math.Abs(at.X - _dragOrigin.X) < DragThreshold) return;
        _dragMoved = true;

        var from = vm.Tabs.IndexOf(_dragging);
        var to = IndexUnder(at);
        if (from >= 0 && to >= 0 && to != from) vm.MoveTab(from, to);
    }

    void OnTabPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = null;
        _dragMoved = false;
    }

    /// <summary>The tab a clicked visual belongs to, or null if the click missed one.</summary>
    static StoreTabViewModel? TabUnder(Visual? visual)
    {
        while (visual != null)
        {
            if (visual is Control { DataContext: StoreTabViewModel tab }) return tab;
            visual = visual.GetVisualParent();
        }
        return null;
    }

    /// <summary>
    /// Which segment the pointer is over, by hit-testing the rendered buttons rather
    /// than assuming they are all the same width — "Deals" and "Steam" are not.
    /// </summary>
    int IndexUnder(Point at)
    {
        if (DataContext is not StoreViewModel vm) return -1;

        foreach (var button in TabStrip.GetVisualDescendants().OfType<Button>())
        {
            if (button.DataContext is not StoreTabViewModel tab) continue;
            var origin = button.TranslatePoint(default, TabStrip);
            if (origin is not { } left) continue;
            if (at.X >= left.X && at.X <= left.X + button.Bounds.Width)
                return vm.Tabs.IndexOf(tab);
        }

        // Past either end of the strip, snap to that end.
        return at.X < 0 ? 0 : vm.Tabs.Count - 1;
    }
}
