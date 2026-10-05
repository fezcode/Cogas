using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Cogas.Views;

/// <summary>
/// A rounded bar split into up to two filled stretches over a track: games, then
/// everything else, then free space on a drive; or one stretch alone for a
/// store's share or a game's size. Drawn directly rather than built from
/// controls, since the Storage page shows one per game.
/// </summary>
public sealed class SegmentBar : Control
{
    public static readonly StyledProperty<double> FirstProperty = AvaloniaProperty.Register<SegmentBar, double>(nameof(First));
    public static readonly StyledProperty<double> SecondProperty = AvaloniaProperty.Register<SegmentBar, double>(nameof(Second));
    public static readonly StyledProperty<IBrush?> FirstBrushProperty = AvaloniaProperty.Register<SegmentBar, IBrush?>(nameof(FirstBrush));
    public static readonly StyledProperty<IBrush?> SecondBrushProperty = AvaloniaProperty.Register<SegmentBar, IBrush?>(nameof(SecondBrush));
    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<SegmentBar, IBrush?>(nameof(Track));

    static SegmentBar()
    {
        AffectsRender<SegmentBar>(FirstProperty, SecondProperty, FirstBrushProperty, SecondBrushProperty, TrackProperty);
    }

    /// <summary>The first stretch, as a fraction of the whole (0–1).</summary>
    public double First { get => GetValue(FirstProperty); set => SetValue(FirstProperty, value); }

    /// <summary>The second stretch, following the first, as a fraction of the whole.</summary>
    public double Second { get => GetValue(SecondProperty); set => SetValue(SecondProperty, value); }

    public IBrush? FirstBrush { get => GetValue(FirstBrushProperty); set => SetValue(FirstBrushProperty, value); }
    public IBrush? SecondBrush { get => GetValue(SecondBrushProperty); set => SetValue(SecondBrushProperty, value); }
    public IBrush? Track { get => GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var r = h / 2;

        if (Track != null) context.DrawRectangle(Track, null, new Rect(0, 0, w, h), r, r);

        double a = Math.Clamp(First, 0, 1) * w;
        double b = Math.Clamp(Second, 0, 1 - Math.Clamp(First, 0, 1)) * w;
        // Clip to the track's rounded shape so the stretches end as cleanly as it does.
        using (context.PushClip(new RoundedRect(new Rect(0, 0, w, h), r)))
        {
            // A sliver too thin to see still shows, so a small game is never an empty bar.
            if (a > 0 && FirstBrush != null) context.DrawRectangle(FirstBrush, null, new Rect(0, 0, Math.Max(a, 2), h));
            if (b > 0 && SecondBrush != null) context.DrawRectangle(SecondBrush, null, new Rect(a, 0, b, h));
        }
    }
}
