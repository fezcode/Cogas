using Avalonia;
using Avalonia.Media;
using Cogas.Models;
using ReactiveUI;

namespace Cogas.ViewModels;

/// <summary>
/// One stripe in the sidebar spectrum: a platform's color, its mark, and how many
/// games the last scan found for it.
/// </summary>
public sealed class PlatformSwatchViewModel : ViewModelBase
{
    public GameSource Source { get; }
    public string Name { get; }
    public SolidColorBrush Brush { get; }
    public Geometry? Icon { get; }

    int _count;
    public int Count
    {
        get => _count;
        set
        {
            this.RaiseAndSetIfChanged(ref _count, value);
            this.RaisePropertyChanged(nameof(CountText));
        }
    }

    public string CountText => Count switch
    {
        0 => "No games found",
        1 => "1 game",
        _ => $"{Count} games",
    };

    public PlatformSwatchViewModel(GameSource source)
    {
        Source = source;
        Name = source.DisplayName();
        Brush = new SolidColorBrush(Color.Parse(source.DotColor()));
        Icon = LookupIcon(source);
    }

    static Geometry? LookupIcon(GameSource source)
    {
        var key = "Platform" + source switch
        {
            GameSource.Steam => "Steam",
            GameSource.Epic => "Epic",
            GameSource.Gog => "Gog",
            GameSource.Ubisoft => "Ubisoft",
            GameSource.BattleNet => "BattleNet",
            GameSource.Ea => "Ea",
            GameSource.WindowsStore => "WindowsStore",
            _ => "Custom",
        };
        return Application.Current?.Resources.TryGetResource(key, null, out var res) == true
            ? res as Geometry
            : null;
    }
}
