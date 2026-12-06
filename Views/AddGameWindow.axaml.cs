using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Cogas.Models;
using Cogas.Services;

namespace Cogas.Views;

public partial class AddGameWindow : Window
{
    public AddGameWindow()
    {
        InitializeComponent();
        Cogas.Services.ChromeHost.Attach(this);
        Cogas.Services.WindowMaterial.AttachDialog(this);

        TitleBox.TextChanged += (s, e) => UpdateTitlePreview(TitleBox.Text);
        CoverBox.TextChanged += (s, e) => UpdateCoverPreview(CoverBox.Text);
    }

    void UpdateTitlePreview(string? title)
    {
        var display = string.IsNullOrWhiteSpace(title) ? "New Game" : title.Trim();
        PreviewTitle.Text = display;
        PreviewFallbackTitle.Text = display;

        var words = display.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var chars = words.Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray();
        PreviewInitials.Text = chars.Length > 0 ? new string(chars) : "EXE";
    }

    void UpdateCoverPreview(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path.Trim()))
        {
            try
            {
                PreviewCover.Source = new Bitmap(path.Trim());
                PreviewCover.IsVisible = true;
                PreviewFallback.IsVisible = false;
                return;
            }
            catch
            {
                // Fall back to initials on corrupted or non-image format
            }
        }
        PreviewCover.IsVisible = false;
        PreviewFallback.IsVisible = true;
    }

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
        if (files.Count > 0)
        {
            CoverBox.Text = files[0].TryGetLocalPath() ?? "";
        }
    }

    void OnCancel(object? sender, RoutedEventArgs e) => Close(null);

    void OnAdd(object? sender, RoutedEventArgs e)
    {
        var title = TitleBox.Text?.Trim() ?? "";
        var exe = ExeBox.Text?.Trim() ?? "";
        if (title.Length == 0) { ShowError("A title is required."); return; }
        if (exe.Length == 0 || !File.Exists(exe)) { ShowError("Pick an executable that exists."); return; }

        // The cover is read into the database on add, so it has to be a real image
        // file right now — a path that only looks right would store nothing.
        var cover = string.IsNullOrWhiteSpace(CoverBox.Text) ? null : CoverBox.Text!.Trim();
        if (cover != null && !cover.Contains("://"))
        {
            if (!File.Exists(cover)) { ShowError("Pick a cover image that exists, or leave it blank."); return; }
            if (!CoverArtService.IsSupported(cover))
            {
                ShowError("Cover art must be a PNG, JPG, WEBP, BMP or GIF image.");
                return;
            }
        }

        Close(new CustomGame
        {
            Title = title,
            ExePath = exe,
            Args = string.IsNullOrWhiteSpace(ArgsBox.Text) ? null : ArgsBox.Text!.Trim(),
            CoverPath = cover,
        });
    }

    void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBorder.IsVisible = true;
    }
}
