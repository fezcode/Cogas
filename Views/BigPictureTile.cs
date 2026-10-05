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
using Cogas.Services;
using Cogas.ViewModels;

namespace Cogas.Views;

/// <summary>
/// One game in Big Picture's row: a square tile of its cover. The focused one
/// grows (from its foot, so the row stays on one line), gets a white ring — and,
/// in the PlayStation style, a glow — and shows its name underneath; the rest dim
/// a little. How round, how much it grows and whether it glows come from the
/// <see cref="BigPictureStyle"/>. The whole tile is the hit target; the name is not.
/// </summary>
internal sealed class BigPictureTile : Grid
{
    public const double Size = 148;
    public const double Height0 = Size + 44;   // the tile and its name under it

    static readonly Easing Ease = new CubicEaseOut();
    static readonly TransformOperations Rest = Scale(1);
    static readonly IBrush Blank = new SolidColorBrush(Color.Parse("#20242E"));

    readonly double _focusScale;
    readonly TransformOperations _grown;

    readonly Border _body;
    readonly Border _glow;
    readonly Border _ring;
    readonly TextBlock _label;
    readonly Border _art;
    bool _focused;

    public GameItemViewModel Game { get; }

    public BigPictureTile(GameItemViewModel game, BigPictureStyle style)
    {
        Game = game;
        _focusScale = style.TileFocusScale;
        _grown = Scale(_focusScale);
        var corner = style.TileCorner;
        Width = Size;
        Height = Height0;
        Cursor = new Cursor(StandardCursorType.Hand);

        // Until the cover arrives (or when there is none): the platform-coloured
        // gradient and the initials, as the library grid draws it.
        _art = new Border
        {
            Background = game.TileBrush,
            Child = new TextBlock
            {
                Text = game.Initials,
                FontSize = 40, FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        // The glow sits behind the tile so it only shows round the edge.
        // Without a glow, a dark shadow lifts the focused tile off the art instead.
        _glow = new Border
        {
            CornerRadius = new CornerRadius(corner),
            Background = Blank,
            BoxShadow = new BoxShadows(style.TileGlow
                ? new BoxShadow { Color = Color.FromArgb(150, 255, 255, 255), Blur = 30 }
                : new BoxShadow { Color = Color.FromArgb(170, 0, 0, 0), Blur = 22, OffsetY = 8 }),
            Opacity = 0,
            Transitions = Fade(),
        };
        _ring = new Border
        {
            CornerRadius = new CornerRadius(corner + 3),
            Margin = new Thickness(-5),
            BorderThickness = new Thickness(3),
            BorderBrush = Brushes.White,
            Opacity = 0,
            IsHitTestVisible = false,
            Transitions = Fade(),
        };
        _body = new Border
        {
            Width = Size, Height = Size,
            VerticalAlignment = VerticalAlignment.Top,
            RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative),
            RenderTransform = Rest,
            Opacity = 0.7,
            Transitions = new Transitions
            {
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = Ease },
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = Ease },
            },
            Child = new Grid
            {
                Children =
                {
                    _glow,
                    new Border
                    {
                        CornerRadius = new CornerRadius(corner),
                        ClipToBounds = true,
                        Background = Blank,
                        Child = _art,
                    },
                    _ring,
                }
            },
        };
        _label = new TextBlock
        {
            Text = game.Title,
            FontSize = 17, FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1,
            VerticalAlignment = VerticalAlignment.Top,
            // Wider than the tile: names are longer than tiles are wide.
            Margin = new Thickness(-100, Size + 14, -100, 0),
            IsHitTestVisible = false,
            Opacity = 0,
            Transitions = Fade(),
        };
        Children.Add(_body);
        Children.Add(_label);
    }

    public void SetFocused(bool on)
    {
        _focused = on;
        _body.RenderTransform = on ? _grown : Rest;
        _body.Opacity = on ? 1 : 0.7;
        _glow.Opacity = _ring.Opacity = _label.Opacity = on ? 1 : 0;
    }

    /// <summary>A quick push outwards and back, the "got it" on Play.</summary>
    public void Pulse(Action<int, Action> later)
    {
        _body.RenderTransform = Scale(_focusScale * 1.08);
        later(160, () => _body.RenderTransform = _focused ? _grown : Rest);
    }

    /// <summary>
    /// Steam's own cover from its local cache when there is one, as the Hisashi
    /// widget does — it is current where the CDN's unhashed copy may not be — else
    /// the cover the library already shows; a cover the user picked wins over both.
    /// With no cover anywhere, the game's own exe icon on its colour. The initials
    /// stay if there is not even that.
    /// </summary>
    public async Task LoadArt(CoverCache covers, HeroArtService art)
    {
        try
        {
            var steamCover = Game.HasCustomCover ? null : (await art.ForAsync(Game, searchSteam: false)).Cover;
            var cover = (steamCover != null ? await covers.GetAsync(steamCover) : null)
                        ?? Game.Cover
                        ?? await covers.GetAsync(Game.EffectiveCoverUrl);
            // Swapped in outright: the tiles are still rising into place when art arrives.
            if (cover != null)
            {
                _art.Child = new Image { Source = cover, Stretch = Stretch.UniformToFill };
                return;
            }
            if (await art.IconAsync(Game) is { } icon)
            {
                _art.Background = icon.Ground();
                _art.Child = IconImage(icon, Size * 0.56);
            }
        }
        catch
        {
            // A tile with initials is fine; a tile that throws is not.
        }
    }

    internal static Image IconImage(GameIcon icon, double size)
    {
        var image = new Image
        {
            Source = icon.Image, Width = size, Height = size,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
        return image;
    }

    static Transitions Fade() => new()
    {
        new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = Ease },
    };

    static TransformOperations Scale(double s) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"scale({s:0.###})"));
}
