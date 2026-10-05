using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Cogas.Views;

/// <summary>
/// The XMB's wave: a few translucent ribbons of light drifting slowly across the
/// screen, each a band between two sine curves whose phases move at their own
/// pace. Animated on the window's own frame clock, and only while it is on screen.
/// </summary>
public sealed class XmbWave : Control
{
    readonly (double Amp, double Freq, double Speed, double Offset, double Width, byte Alpha)[] _ribbons =
    {
        (46, 1.15, 0.22, 0.60, 34, 34),
        (30, 1.70, -0.31, 0.63, 18, 26),
        (58, 0.80, 0.15, 0.57, 60, 18),
    };

    TimeSpan? _start;
    double _t;
    bool _running;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _running = true;
        Next();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _running = false;
        base.OnDetachedFromVisualTree(e);
    }

    void Next() => TopLevel.GetTopLevel(this)?.RequestAnimationFrame(time =>
    {
        if (!_running) return;
        _start ??= time;
        _t = (time - _start.Value).TotalSeconds;
        InvalidateVisual();
        Next();
    });

    public override void Render(DrawingContext context)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        const int steps = 96;

        foreach (var (amp, freq, speed, offset, width, alpha) in _ribbons)
        {
            double phase = _t * speed * Math.PI * 2;
            double Y(double x, double shift) =>
                h * offset + Math.Sin(x / w * Math.PI * 2 * freq + phase + shift) * amp
                           + Math.Sin(x / w * Math.PI * 3.1 + phase * 0.6) * amp * 0.25;

            var band = new StreamGeometry();
            using (var g = band.Open())
            {
                g.BeginFigure(new Point(0, Y(0, 0)), true);
                for (int i = 1; i <= steps; i++) { var x = w * i / steps; g.LineTo(new Point(x, Y(x, 0))); }
                for (int i = steps; i >= 0; i--) { var x = w * i / steps; g.LineTo(new Point(x, Y(x, 0.55) + width)); }
                g.EndFigure(true);
            }
            var fill = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(alpha, 255, 255, 255), 0),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 1),
                },
            };
            context.DrawGeometry(fill, null, band);

            // A finer, brighter thread along the top of each ribbon.
            var edge = new StreamGeometry();
            using (var g = edge.Open())
            {
                g.BeginFigure(new Point(0, Y(0, 0)), false);
                for (int i = 1; i <= steps; i++) { var x = w * i / steps; g.LineTo(new Point(x, Y(x, 0))); }
                g.EndFigure(false);
            }
            context.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(alpha * 2.2), 255, 255, 255)), 1.2), edge);
        }
    }
}
