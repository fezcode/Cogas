using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Cogas.Models;
using Cogas.ViewModels;

namespace Cogas.Views;

/// <summary>
/// Big Picture in the Xbox 360's launch dashboard style, "the Blades" (2005).
/// Each shelf is a blade: the open one fills the middle in glossy lime-to-green,
/// the others fold away as narrow blades on either side, labelled up their
/// edge, and Left / Right slides from one to the next. Inside the open blade the
/// games are a list — the chosen one on a white bar with green text, the way the
/// dashboard's menus read — and a pane beside it carries the game's art, logo,
/// details and Play, which the window supplies (<c>artHost</c>, <c>info</c>) so
/// that loading art and launching work the same as in every other style.
/// Behind it all, the dashboard's dark backdrop with its green orb and rings.
/// </summary>
internal sealed class BladesHome : Grid, IShelfListHome
{
    public const double RowH = 40, RowGap = 4;
    const double FoldW = 30;
    const int MaxFolds = 4;                  // per side; a long shelf list stays readable
    const double ListViewport = 452;         // the list's height on the 720-unit stage

    static readonly Easing Out = new CubicEaseOut();
    static readonly Color Lime = Color.Parse("#B5E655");
    static readonly Color Green = Color.Parse("#4E9E25");
    static readonly Color Deep = Color.Parse("#245C10");
    static readonly IBrush Chosen = new SolidColorBrush(Color.Parse("#1E5A0C"));
    static readonly IBrush ChosenStore = new SolidColorBrush(Color.Parse("#4E9E25"));
    static readonly IBrush RowText = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255));
    static readonly IBrush RowStore = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));

    readonly StackPanel _leftFolds = new() { Orientation = Orientation.Horizontal };
    readonly StackPanel _rightFolds = new() { Orientation = Orientation.Horizontal };
    readonly Grid _blade;
    readonly TextBlock _title = new() { FontSize = 40, FontWeight = FontWeight.Light, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Bottom };
    readonly TextBlock _subtitle = new() { FontSize = 16, Foreground = RowStore, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(14, 0, 0, 7) };
    readonly StackPanel _list = new() { Spacing = RowGap, VerticalAlignment = VerticalAlignment.Top };
    readonly TextBlock _empty = new() { FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = RowText, TextWrapping = TextWrapping.Wrap, IsVisible = false, Margin = new Thickness(14, 10, 0, 0) };
    readonly List<(Border Row, TextBlock Title, TextBlock Store)> _rows = new();
    readonly TileStrip _scroll = new(RowH, RowGap, ListViewport, 0);
    readonly Action<int> _openShelf;
    readonly Action<int> _pointRow;
    readonly Action<int> _clickRow;
    double _offset;
    int _focus = -1;

    /// <param name="artHost">Where the window cross-fades the focused game's art.</param>
    /// <param name="info">The window's logo, store, meta and Play / Details buttons.</param>
    /// <param name="hint">The window's key or controller hint, shown along the blade's foot.</param>
    public BladesHome(Panel artHost, Control info, Control hint,
                      Action<int> openShelf, Action<int> pointRow, Action<int> clickRow)
    {
        _openShelf = openShelf;
        _pointRow = pointRow;
        _clickRow = clickRow;

        ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
        Margin = new Thickness(36, 74, 36, 30);

        Grid.SetColumn(_leftFolds, 0);
        Grid.SetColumn(_rightFolds, 2);
        Children.Add(_leftFolds);
        Children.Add(_rightFolds);

        // The list on the left of the blade, the game's pane on the right.
        _list.RenderTransform = At(0, 0);
        _list.Transitions = new Transitions
        {
            new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = Out },
        };
        var listClip = new Border
        {
            Height = ListViewport, VerticalAlignment = VerticalAlignment.Top,
            ClipToBounds = true,
            Child = new Panel { Children = { _list, _empty } },
        };

        var art = new Border
        {
            Height = 230, CornerRadius = new CornerRadius(8), ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), BorderThickness = new Thickness(1),
            Child = artHost,
        };
        var pane = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)),
            Padding = new Thickness(16),
            Margin = new Thickness(22, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel { Spacing = 16, Children = { art, info } },
        };

        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("46*,54*"), Margin = new Thickness(26, 0, 26, 0) };
        content.Children.Add(listClip);
        Grid.SetColumn(pane, 1);
        content.Children.Add(pane);

        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(36, 14, 30, 12),
            Children = { _title, _subtitle },
        };
        hint.Margin = new Thickness(36, 0, 30, 16);
        hint.VerticalAlignment = VerticalAlignment.Bottom;

        var body = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        body.Children.Add(header);
        Grid.SetRow(content, 1);
        body.Children.Add(content);
        Grid.SetRow(hint, 2);
        body.Children.Add(hint);

        _blade = new Grid
        {
            Children =
            {
                new Border
                {
                    CornerRadius = new CornerRadius(14),
                    Background = BladeBrush(Lime, Green, Deep),
                    BoxShadow = new BoxShadows(new BoxShadow { Color = Color.FromArgb(160, 0, 0, 0), Blur = 30, OffsetX = 0, OffsetY = 10 }),
                },
                // The gloss across the top of every blade.
                new Border
                {
                    CornerRadius = new CornerRadius(14, 14, 0, 0),
                    Height = 120, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false,
                    Background = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(110, 255, 255, 255), 0),
                            new GradientStop(Color.FromArgb(0, 255, 255, 255), 1),
                        },
                    },
                },
                body,
            },
            Transitions = new Transitions
            {
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = Out },
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200) },
            },
        };
        Grid.SetColumn(_blade, 1);
        Children.Add(_blade);
    }

    /// <summary>The dashboard behind the blades: near black, a green orb glowing at the left, faint rings.</summary>
    public static Control Backdrop()
    {
        var rings = new Canvas { IsHitTestVisible = false };
        foreach (var (w, h, x, y, a) in new[] { (1500.0, 760.0, -620.0, -40.0, 34), (1200.0, 560.0, -420.0, 80.0, 26), (900.0, 420.0, -260.0, 150.0, 20) })
        {
            var ring = new Ellipse { Width = w, Height = h, Stroke = new SolidColorBrush(Color.FromArgb((byte)a, 255, 255, 255)), StrokeThickness = 1.5 };
            Canvas.SetLeft(ring, x);
            Canvas.SetTop(ring, y);
            rings.Children.Add(ring);
        }
        return new Grid
        {
            IsHitTestVisible = false,
            Children =
            {
                new Border { Background = new SolidColorBrush(Color.Parse("#050705")) },
                new Border
                {
                    Background = new RadialGradientBrush
                    {
                        Center = new RelativePoint(0.12, 0.55, RelativeUnit.Relative),
                        GradientOrigin = new RelativePoint(0.12, 0.55, RelativeUnit.Relative),
                        RadiusX = new RelativeScalar(0.75, RelativeUnit.Relative),
                        RadiusY = new RelativeScalar(1.0, RelativeUnit.Relative),
                        GradientStops =
                        {
                            new GradientStop(Color.FromArgb(150, 92, 190, 40), 0),
                            new GradientStop(Color.FromArgb(50, 40, 110, 20), 0.45),
                            new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
                        },
                    },
                },
                rings,
            }
        };
    }

    static IBrush BladeBrush(Color top, Color middle, Color bottom) => new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(top, 0),
            new GradientStop(middle, 0.35),
            new GradientStop(bottom, 1),
        },
    };

    static Color Shade(Color c, double f) => Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    /// <summary>
    /// Opens a blade. <paramref name="current"/> is its place among
    /// <paramref name="shelves"/>, or -1 for a search, which opens as a blade of
    /// its own. <paramref name="direction"/> is which way it slides in from.
    /// </summary>
    public void SetShelves(IReadOnlyList<BigPictureShelf> shelves, int current, string title, string subtitle, int direction)
    {
        _title.Text = title;
        _subtitle.Text = subtitle;

        _leftFolds.Children.Clear();
        _rightFolds.Children.Clear();
        int pivot = current < 0 ? -1 : current;
        // Left: the blades before this one, the nearest closest to it.
        int firstLeft = Math.Max(0, pivot - MaxFolds);
        for (int i = firstLeft; i < pivot; i++)
            _leftFolds.Children.Add(Fold(shelves[i], i, pivot - i, more: i == firstLeft && firstLeft > 0));
        // Right: the blades after it. A search sits in front of all of them.
        int start = pivot + 1;
        int lastRight = Math.Min(shelves.Count - 1, start + MaxFolds - 1);
        for (int i = start; i <= lastRight; i++)
            _rightFolds.Children.Add(Fold(shelves[i], i, i - pivot, more: i == lastRight && lastRight < shelves.Count - 1));

        if (direction != 0)
        {
            var transitions = _blade.Transitions;
            _blade.Transitions = null;
            _blade.Opacity = 0.2;
            _blade.RenderTransform = At(direction * 70, 0);
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _blade.Transitions = transitions;
                _blade.Opacity = 1;
                _blade.RenderTransform = At(0, 0);
            }, Avalonia.Threading.DispatcherPriority.Render);
        }
    }

    /// <summary>A folded blade: darker the further it is from the open one, its name up its edge.</summary>
    Control Fold(BigPictureShelf shelf, int index, int distance, bool more)
    {
        var shade = Math.Max(0.35, 0.85 - distance * 0.12);
        var label = new LayoutTransformControl
        {
            LayoutTransform = new RotateTransform(-90),
            VerticalAlignment = VerticalAlignment.Bottom,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 22),
            Child = new TextBlock
            {
                Text = more ? shelf.Name + "  …" : shelf.Name,
                FontSize = 14, FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                MaxWidth = 380, TextTrimming = TextTrimming.CharacterEllipsis,
            },
        };
        var fold = new Border
        {
            Width = FoldW,
            // Further blades stand a little shorter, as if further back.
            Margin = new Thickness(0, 8 + distance * 7, 0, 8 + distance * 7),
            CornerRadius = new CornerRadius(10),
            Background = BladeBrush(Shade(Lime, shade), Shade(Green, shade), Shade(Deep, shade)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)), BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = label,
        };
        ToolTip.SetTip(fold, string.Create(CultureInfo.CurrentCulture, $"{shelf.Name}  ·  {shelf.Games.Count} games"));
        fold.PointerPressed += (_, e) => { e.Handled = true; _openShelf(index); };
        return fold;
    }

    /// <summary>The blade's list: one row per game, title on the left, store on the right.</summary>
    public void SetList(IReadOnlyList<GameItemViewModel> games, string? emptyText)
    {
        _list.Children.Clear();
        _rows.Clear();
        _focus = -1;
        for (int i = 0; i < games.Count; i++)
        {
            var index = i;
            var game = games[i];
            var title = new TextBlock
            {
                Text = game.Title, FontSize = 18, FontWeight = FontWeight.SemiBold,
                Foreground = RowText, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var store = new TextBlock
            {
                Text = (game.Installed ? BigPictureShelf.StoreOf(game) : BigPictureShelf.InstallStoreOf(game)).DisplayName().ToUpperInvariant(),
                FontSize = 11, FontWeight = FontWeight.Bold, LetterSpacing = 1.2,
                Foreground = RowStore, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
            };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            grid.Children.Add(title);
            Grid.SetColumn(store, 1);
            grid.Children.Add(store);
            var row = new Border
            {
                Height = RowH, Padding = new Thickness(14, 0, 14, 0),
                CornerRadius = new CornerRadius(6),
                Cursor = new Cursor(StandardCursorType.Hand),
                Background = Brushes.Transparent,
                Child = grid,
            };
            row.PointerEntered += (_, _) => _pointRow(index);
            row.PointerMoved += (_, _) => _pointRow(index);
            row.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed) _clickRow(index);
            };
            _rows.Add((row, title, store));
            _list.Children.Add(row);
        }
        _empty.Text = emptyText ?? "";
        _empty.IsVisible = games.Count == 0 && !string.IsNullOrEmpty(emptyText);

        // A new blade's list starts at its top, not wherever the last one was.
        var transitions = _list.Transitions;
        _list.Transitions = null;
        _offset = 0;
        _list.RenderTransform = At(0, 0);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _list.Transitions = transitions, Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>Moves the white bar to <paramref name="index"/> and scrolls it into view.</summary>
    public void SetFocus(int index)
    {
        if (_focus >= 0 && _focus < _rows.Count) Paint(_focus, false);
        _focus = index;
        if (index < 0 || index >= _rows.Count) return;
        Paint(index, true);
        _offset = _scroll.Follow(index, _offset, _rows.Count);
        _list.RenderTransform = At(0, -_offset);
    }

    void Paint(int index, bool on)
    {
        var (row, title, store) = _rows[index];
        row.Background = on ? Brushes.White : Brushes.Transparent;
        row.BoxShadow = on
            ? new BoxShadows(new BoxShadow { Color = Color.FromArgb(110, 0, 0, 0), Blur = 10, OffsetY = 3 })
            : default;
        title.Foreground = on ? Chosen : RowText;
        store.Foreground = on ? ChosenStore : RowStore;
    }

    /// <summary>Rows that fit in the list at once, for Page Up / Down.</summary>
    public int VisibleRows => (int)(ListViewport / (RowH + RowGap));

    static TransformOperations At(double x, double y) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"translate({x:0.##}px,{y:0.##}px)"));
}
