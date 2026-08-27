using Avalonia.Controls;
using Avalonia.Input;
using Cogas.ViewModels;

namespace Cogas.Views;

public partial class StoreView : UserControl
{
    public StoreView() => InitializeComponent();

    // Backspace in the empty input eats the most recent tag pill, so the pills
    // delete like text even though they are not text.
    void OnSteamSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Back || sender is not TextBox box || !string.IsNullOrEmpty(box.Text)) return;
        (DataContext as StoreViewModel)?.Steam.RemoveLastTag();
        e.Handled = true;
    }
}
