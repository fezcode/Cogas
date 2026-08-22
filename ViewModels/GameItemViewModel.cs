using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

public sealed class GameItemViewModel : ViewModelBase
{
    public LibraryItem Item { get; }

    public GameItemViewModel(LibraryItem item)
    {
        Item = item;
        Initials = MakeInitials(item.Title);
        AccentBrush = new SolidColorBrush(Color.Parse(item.Entries[0].Source.Accent()));
    }

    public string Title => Item.Title;
    public bool Installed => Item.Installed;
    public string StateText => Installed ? "Installed" : "Owned · not installed";
    public string Badges => string.Join("  ·  ", Item.Sources.Select(s => s.DisplayName()));
    public string Initials { get; }
    public IBrush AccentBrush { get; }
    public bool CanLaunch => Item.Launchable != null;
    public bool IsCustom => Item.Entries.Count == 1 && Item.Entries[0].Source == GameSource.Custom;

    public string? InstallDir => Item.Entries.FirstOrDefault(e => e.InstallDir != null)?.InstallDir;

    public string SizeText
    {
        get
        {
            var bytes = Item.Entries.Select(e => e.SizeBytes).FirstOrDefault(b => b != null);
            return bytes == null ? "" : $"{bytes.Value / 1073741824.0:0.0} GB on disk";
        }
    }

    public IEnumerable<string> EntryLines => Item.Entries.Select(e =>
        $"{e.Source.DisplayName()} — {(e.Installed ? "installed" : "owned")}" +
        (e.InstallDir != null ? $" — {e.InstallDir}" : ""));

    Bitmap? _cover;
    public Bitmap? Cover
    {
        get => _cover;
        private set
        {
            this.RaiseAndSetIfChanged(ref _cover, value);
            this.RaisePropertyChanged(nameof(HasCover));
        }
    }

    public bool HasCover => Cover != null;

    public async Task LoadCoverAsync(CoverCache cache)
    {
        if (_cover != null || Item.CoverUrl == null) return;
        var bmp = await cache.GetAsync(Item.CoverUrl).ConfigureAwait(false);
        if (bmp != null)
            await Dispatcher.UIThread.InvokeAsync(() => Cover = bmp);
    }

    static string MakeInitials(string title)
    {
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var chars = words.Take(2).Select(w => char.ToUpperInvariant(w[0])).ToArray();
        return chars.Length > 0 ? new string(chars) : "?";
    }
}
