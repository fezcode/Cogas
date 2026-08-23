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

    /// <summary>
    /// Ink for the logo sitting on <see cref="Brush"/>. Platform colors run from
    /// near-black to pale gray, so the mark picks whichever keeps it legible.
    /// </summary>
    public SolidColorBrush ForegroundBrush { get; }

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
        var color = Color.Parse(source.DotColor());
        Brush = new SolidColorBrush(color);
        ForegroundBrush = new SolidColorBrush(IsLight(color) ? Color.Parse("#14140F") : Colors.White);
        Icon = LookupIcon(source);
    }

    /// <summary>Rec. 709 relative luminance; above ~0.6 the color needs dark ink.</summary>
    static bool IsLight(Color c) =>
        (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0 > 0.6;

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
