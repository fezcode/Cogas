using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Cogas.ViewModels;

namespace Cogas.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    async void OnChooseGuidesVault(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } top || DataContext is not SettingsViewModel { Guides: { } guides }) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose your guides vault",
            AllowMultiple = false,
        });
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } folder) guides.UseVault(folder);
    }
}
