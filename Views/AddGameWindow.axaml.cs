using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Cogas.Models;

namespace Cogas.Views;

public partial class AddGameWindow : Window
{
    public AddGameWindow() => InitializeComponent();

    async void OnBrowseExe(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the game executable",
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Programs") { Patterns = new[] { "*.exe", "*.bat", "*.cmd", "*.lnk" } },
                FilePickerFileTypes.All,
            },
        });
        if (files.Count == 0) return;
        ExeBox.Text = files[0].TryGetLocalPath() ?? "";
        if (string.IsNullOrWhiteSpace(TitleBox.Text) && !string.IsNullOrEmpty(ExeBox.Text))
            TitleBox.Text = Path.GetFileNameWithoutExtension(ExeBox.Text);
    }

    async void OnBrowseCover(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a cover image",
            FileTypeFilter = new[] { FilePickerFileTypes.ImageAll },
        });
        if (files.Count > 0) CoverBox.Text = files[0].TryGetLocalPath() ?? "";
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    void OnAdd(object? sender, RoutedEventArgs e)
    {
        var title = TitleBox.Text?.Trim() ?? "";
        var exe = ExeBox.Text?.Trim() ?? "";
        if (title.Length == 0) { ShowError("A title is required."); return; }
        if (exe.Length == 0 || !File.Exists(exe)) { ShowError("Pick an executable that exists."); return; }

        Close(new CustomGame
        {
            Title = title,
            ExePath = exe,
            Args = string.IsNullOrWhiteSpace(ArgsBox.Text) ? null : ArgsBox.Text!.Trim(),
            CoverPath = string.IsNullOrWhiteSpace(CoverBox.Text) ? null : CoverBox.Text!.Trim(),
        });
    }

    void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }
}
