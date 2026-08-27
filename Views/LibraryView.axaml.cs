using Avalonia.Controls;
using Avalonia.Input;
using Cogas.ViewModels;

namespace Cogas.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    void OnItemsDoubleTapped(object? sender, TappedEventArgs e) =>
        (DataContext as LibraryViewModel)?.LaunchSelected();

    // The cover grids cannot virtualize (wrapping panels build every container), so the
    // list grows page by page instead: another page whenever the reader is within a
    // screen or so of the end. Loading a page grows the extent, which fires this event
    // again — so a viewport the first page did not fill keeps filling on its own.
    void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        if (sv.Offset.Y + sv.Viewport.Height >= sv.Extent.Height - 800)
            (DataContext as LibraryViewModel)?.LoadMore();
    }
}
