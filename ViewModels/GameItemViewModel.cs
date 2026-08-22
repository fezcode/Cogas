using System.Reactive;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>One platform line in the detail pane, with its store-page link.</summary>
public sealed class GameEntryLineViewModel
{
    public string Text { get; }
    public bool HasStorePage { get; }
    public ReactiveCommand<Unit, Unit> OpenStoreCommand { get; }

    public GameEntryLineViewModel(GameEntry entry)
    {
        Text = $"{entry.Source.DisplayName()} — {(entry.Installed ? "installed" : "owned")}" +
               (entry.InstallDir != null ? $"\n{entry.InstallDir}" : "");
        var url = StoreLinks.For(entry);
        HasStorePage = url != null;
        OpenStoreCommand = ReactiveCommand.Create(() =>
        {
            if (url != null) Launcher.OpenUrl(url);
        });
    }
}

public sealed class GameItemViewModel : ViewModelBase
{
    public LibraryItem Item { get; }

    public GameItemViewModel(LibraryItem item)
    {
        Item = item;
        Initials = MakeInitials(item.Title);
        TileBrush = new SolidColorBrush(Color.Parse(item.Entries[0].Source.TileColor()));
        DotBrushes = item.Sources
            .Select(s => new SolidColorBrush(Color.Parse(s.DotColor())))
            .ToList();
        EntryLines = item.Entries.Select(e => new GameEntryLineViewModel(e)).ToList();
    }

    public string Title => Item.Title;
    public bool Installed => Item.Installed;
    public string StateText => Installed ? "Installed" : "Owned · not installed";
    public string Badges => string.Join("  ·  ", Item.Sources.Select(s => s.DisplayName()));
    public string Initials { get; }
    public IBrush TileBrush { get; }
    public List<SolidColorBrush> DotBrushes { get; }
    public List<GameEntryLineViewModel> EntryLines { get; }
    public bool CanLaunch => Item.Launchable != null;
    public bool IsCustom => Item.Entries.Count == 1 && Item.Entries[0].Source == GameSource.Custom;

    public string SizeText
    {
        get
        {
            var bytes = Item.Entries.Select(e => e.SizeBytes).FirstOrDefault(b => b != null);
            return bytes == null ? "" : $"{bytes.Value / 1073741824.0:0.0} GB on disk";
        }
    }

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
