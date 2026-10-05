using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Cogas.Models;
using Cogas.ViewModels;

namespace Cogas.Views;

/// <summary>
/// Big Picture as the PlayStation 3's XrossMediaBar. A colour that follows the
/// month and the hour, with the wave drifting across it and the focused game's
/// background art faintly behind; the shelves as a bar of icons across the upper
/// third, the open one held in place with its name beneath while the others slide
/// past; and the shelf's games as a column crossing the bar — the focused one
/// large and lit just under it, the ones after it running down the screen, and
/// the ones already passed stacked above the bar, fading, as the PS3 did.
/// </summary>
internal sealed class XmbHome : Grid, IShelfListHome
{
    const double BarY = 170;                 // the centre line of the shelf icons
    const double Spacing = 132;              // between shelf icons
    const double ThumbW = 176, ThumbH = 99;  // a game's icon at full size, 16:9
    const double Small = 0.6;                // the size of every game but the focused one
    const double RowGap = 74;                // between unfocused games
    const double FocusY = BarY + 64;         // where the focused game sits

    static readonly Easing Out = new CubicEaseOut();
    static readonly IBrush Soft = new SolidColorBrush(Color.FromArgb(215, 255, 255, 255));

    readonly double _barX;                   // the open shelf's icon centre
    readonly Canvas _shelfStrip = new();
    readonly Canvas _list = new();
    readonly TextBlock _empty = new() { FontSize = 22, FontWeight = FontWeight.Light, Foreground = Brushes.White, IsVisible = false };
    readonly List<Row> _rows = new();
    readonly Func<GameItemViewModel, Task<(Bitmap? Image, bool Fill)>> _thumb;
    readonly Func<GameItemViewModel, string> _subtitle;
    readonly Action<int> _clickRow, _openShelf;
    readonly Border _sky;
    int _focus = -1;

    /// <summary>
    /// One game. Moving and shrinking live on two different elements: as one
    /// transform, "translate then scale" scaled the translation too, which piled
    /// the smaller games on top of each other and over the focused one.
    /// </summary>
    sealed record Row(Border Mover, Grid Body, Border Thumb, TextBlock Title, TextBlock Sub, GameItemViewModel Game)
    {
        public bool Loaded { get; set; }
    }

    /// <param name="artHost">Where the window cross-fades the focused game's art; shown faint, under the wave.</param>
    /// <param name="hint">The window's key or controller hint, shown at the bottom right.</param>
    /// <param name="thumb">A game's wide icon — Steam's header, a cover, its exe icon — and whether it fills the frame or sits in it.</param>
    /// <param name="subtitle">The line under the focused game.</param>
    public XmbHome(double designW, Panel artHost, Control hint,
                   Func<GameItemViewModel, Task<(Bitmap? Image, bool Fill)>> thumb, Func<GameItemViewModel, string> subtitle,
                   Action<int> openShelf, Action<int> clickRow)
    {
        _barX = Math.Round(designW * 0.2);
        _thumb = thumb;
        _subtitle = subtitle;
        _openShelf = openShelf;
        _clickRow = clickRow;

        _sky = new Border { IsHitTestVisible = false };
        Paint(DateTime.Now);
        artHost.Opacity = 0.32;
        artHost.IsHitTestVisible = false;

        _shelfStrip.RenderTransform = At(0, 0);
        _shelfStrip.Transitions = new Transitions
        {
            new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = Out },
        };
        _empty.Margin = new Thickness(_barX - ThumbW * Small / 2, FocusY + 20, 0, 0);
        _empty.HorizontalAlignment = HorizontalAlignment.Left;
        _empty.VerticalAlignment = VerticalAlignment.Top;

        hint.HorizontalAlignment = HorizontalAlignment.Right;
        hint.VerticalAlignment = VerticalAlignment.Bottom;
        hint.Margin = new Thickness(0, 0, 40, 26);

        Children.Add(_sky);
        Children.Add(artHost);
        // A wash over the art, so it reads as part of the sky rather than a picture on it.
        Children.Add(new Border
        {
            IsHitTestVisible = false,
            Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(150, 0, 0, 0), 0),
                    new GradientStop(Color.FromArgb(40, 0, 0, 0), 0.6),
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 1),
                },
            },
        });
        Children.Add(new XmbWave { IsHitTestVisible = false });
        Children.Add(_list);
        Children.Add(_shelfStrip);
        Children.Add(_empty);
        Children.Add(hint);
    }

    /// <summary>The month's colour at this hour, top to bottom. Called again each minute by the window's clock.</summary>
    public void Paint(DateTime now)
    {
        var (top, bottom) = XmbPalette.For(now);
        _sky.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.3, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromRgb(top.R, top.G, top.B), 0),
                new GradientStop(Color.FromRgb(bottom.R, bottom.G, bottom.B), 1),
            },
        };
    }

    public int VisibleRows => 5;

    // ---- the bar of shelves ----

    public void SetShelves(IReadOnlyList<BigPictureShelf> shelves, int current, string title, string subtitle, int direction)
    {
        _shelfStrip.Children.Clear();
        var items = new List<(string Name, Geometry? Glyph, int Index)>();
        if (current < 0) items.Add((title, Resource("IconSearch"), -1));
        for (int i = 0; i < shelves.Count; i++) items.Add((shelves[i].Name, Icon(shelves[i]), i));
        int focused = current < 0 ? 0 : current;

        for (int k = 0; k < items.Count; k++)
        {
            var (name, glyph, index) = items[k];
            bool on = k == focused;
            var icon = new PathIcon
            {
                Data = glyph,
                Width = on ? 46 : 34, Height = on ? 46 : 34,
                Foreground = Brushes.White,
                Opacity = on ? 1 : 0.55,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            var label = new TextBlock
            {
                Text = name, FontSize = 17, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsVisible = on, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 10, 0, 0),
            };
            var item = new StackPanel
            {
                Width = 220,
                Children = { icon, label },
                Cursor = new Cursor(StandardCursorType.Hand),
                Background = Brushes.Transparent,
            };
            if (on) item.Effect = new DropShadowEffect { BlurRadius = 18, OffsetX = 0, OffsetY = 0, Color = Colors.White, Opacity = 0.5 };
            ToolTip.SetTip(item, name);
            if (index >= 0) item.PointerPressed += (_, e) => { e.Handled = true; _openShelf(index); };
            Canvas.SetLeft(item, k * Spacing - 110);
            Canvas.SetTop(item, BarY - (on ? 23 : 17));
            _shelfStrip.Children.Add(item);
        }

        // The open shelf stays where it is; the bar slides under it.
        var target = At(_barX - focused * Spacing, 0);
        if (direction == 0)
        {
            var transitions = _shelfStrip.Transitions;
            _shelfStrip.Transitions = null;
            _shelfStrip.RenderTransform = target;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _shelfStrip.Transitions = transitions, Avalonia.Threading.DispatcherPriority.Background);
        }
        else
        {
            _shelfStrip.RenderTransform = target;
        }
    }

    static readonly Geometry Clock = Geometry.Parse(
        "M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20zm0 2a8 8 0 1 1 0 16 8 8 0 0 1 0-16zm-1 3v6l5 3 1-1.6-4-2.4V7z");

    static Geometry? Resource(string key) =>
        Application.Current?.TryGetResource(key, null, out var g) == true ? g as Geometry : null;

    /// <summary>Each shelf's icon on the bar; a store shelf wears that store's own mark.</summary>
    static Geometry? Icon(BigPictureShelf shelf) => shelf.Kind switch
    {
        ShelfKind.All => Resource("IconLibrary"),
        ShelfKind.Recent => Clock,
        ShelfKind.Store when shelf.Games.Count > 0 =>
            Resource("Platform" + BigPictureShelf.StoreOf(shelf.Games[0])) ?? Resource("IconStore"),
        ShelfKind.Collection => Resource("IconFolder"),
        ShelfKind.Genre => Resource("IconDeals"),
        ShelfKind.NotInstalled => Resource("IconDownload"),
        _ => Resource("IconSearch"),
    };

    // ---- the column of games ----

    public void SetList(IReadOnlyList<GameItemViewModel> games, string? emptyText)
    {
        _list.Children.Clear();
        _rows.Clear();
        _focus = -1;
        for (int i = 0; i < games.Count; i++)
        {
            var index = i;
            var game = games[i];
            var thumb = new Border
            {
                Width = ThumbW, Height = ThumbH, CornerRadius = new CornerRadius(4), ClipToBounds = true,
                Background = game.TileBrush,
                Child = new TextBlock
                {
                    Text = game.Initials, FontSize = 30, FontWeight = FontWeight.Bold, Foreground = Soft,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var title = new TextBlock
            {
                Text = game.Title, FontSize = 30, FontWeight = FontWeight.Light, Foreground = Brushes.White,
                MaxWidth = 900, TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var sub = new TextBlock { FontSize = 18, Foreground = Soft, Opacity = 0, Margin = new Thickness(0, 6, 0, 0) };
            var text = new StackPanel
            {
                Margin = new Thickness(26, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Children = { title, sub },
            };
            var body = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,Auto"),
                Background = Brushes.Transparent,
                // Shrinks from its top left, so a row's top stays where the mover puts it.
                RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative),
                RenderTransform = Scale(Small),
                Transitions = new Transitions
                {
                    new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = Out },
                },
            };
            body.Children.Add(thumb);
            Grid.SetColumn(text, 1);
            body.Children.Add(text);
            var mover = new Border
            {
                Child = body,
                Cursor = new Cursor(StandardCursorType.Hand),
                Background = Brushes.Transparent,
                Opacity = 0,
                RenderTransform = At(0, FocusY),
                Transitions = new Transitions
                {
                    new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = Out },
                    new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) },
                },
            };
            Canvas.SetLeft(mover, _barX - ThumbW / 2);
            // No focus on hover: the rows move when the focus does, so following
            // the pointer would slide another game under it, and another.
            mover.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                if (e.GetCurrentPoint(mover).Properties.IsLeftButtonPressed) _clickRow(index);
            };
            _rows.Add(new Row(mover, body, thumb, title, sub, game));
            _list.Children.Add(mover);
        }
        _empty.Text = emptyText ?? "";
        _empty.IsVisible = games.Count == 0 && !string.IsNullOrEmpty(emptyText);
    }

    /// <summary>
    /// Puts every game in its place around <paramref name="index"/>: that one
    /// large under the bar, those after it below, two of those before it above the
    /// bar, the rest out of sight.
    /// </summary>
    public void SetFocus(int index)
    {
        if (index < 0 || index >= _rows.Count) return;
        _focus = index;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            int k = i - index;
            const double smallH = ThumbH * Small;
            double y, opacity;
            if (k == 0) { y = FocusY; opacity = 1; }
            else if (k > 0) { y = FocusY + ThumbH + 22 + (k - 1) * RowGap; opacity = y + smallH < 720 ? 0.85 : 0; }
            else { y = BarY - 64 - smallH - (-k - 1) * RowGap; opacity = -k <= 2 ? 0.55 / -k : 0; }

            row.Mover.RenderTransform = At(0, y);
            row.Body.RenderTransform = Scale(k == 0 ? 1 : Small);
            row.Mover.Opacity = opacity;
            row.Mover.IsHitTestVisible = opacity > 0;
            row.Sub.Opacity = k == 0 ? 1 : 0;
            row.Thumb.BoxShadow = k == 0
                ? new BoxShadows(new BoxShadow { Color = Color.FromArgb(150, 255, 255, 255), Blur = 26 })
                : default;
            if (k == 0) row.Sub.Text = _subtitle(row.Game);

            // Icons load as they come near, not all at once for a long shelf.
            if (!row.Loaded && k >= -3 && k <= 8)
            {
                row.Loaded = true;
                _ = Load(row);
            }
        }
    }

    async Task Load(Row row)
    {
        (Bitmap? Image, bool Fill) art;
        try { art = await _thumb(row.Game); }
        catch { return; }
        if (art.Image == null) return;
        row.Thumb.Child = art.Fill
            ? new Image { Source = art.Image, Stretch = Stretch.UniformToFill }
            : new Image { Source = art.Image, Width = ThumbH * 0.8, Height = ThumbH * 0.8 };
    }

    static TransformOperations Scale(double s) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"scale({s:0.###})"));

    static TransformOperations At(double x, double y) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"translate({x:0.##}px,{y:0.##}px)"));
}
