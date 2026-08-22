using Avalonia.Controls;
using Avalonia.Input;
using Cogas.ViewModels;

namespace Cogas.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    void OnItemsDoubleTapped(object? sender, TappedEventArgs e) =>
        (DataContext as LibraryViewModel)?.LaunchSelected();
}
