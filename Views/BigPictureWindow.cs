using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using Cogas.ViewModels;

namespace Cogas.Views;

/// <summary>What Big Picture is opened with: the games, and where to start.</summary>
internal sealed record BigPictureContent(
    IReadOnlyList<GameItemViewModel> Playable,
    IReadOnlyList<GameItemViewModel> NotInstalled,
    IReadOnlyList<(long Id, string Name)> Collections,
    GameItemViewModel? Selected,
    bool LibraryEmpty);

/// <summary>
/// Big Picture: the library as a console's home screen, full screen on the
/// monitor Cogas is on. The focused game fills the screen with its hero art
/// under its logo, which store it launches from and a Play button; the games
/// sit in a row of square tiles along the bottom, and tabs across the top
/// narrow them to a store, a collection, a genre, or the games owned but not
/// installed. It is driven by keyboard, mouse or an Xbox-style controller alike
/// (see BigPictureWindow.Input.cs): browse, open a game's details, type to
/// search, change the sort. Launching keeps it open with the game shown as
/// now playing (BigPictureWindow.Playing.cs). Its own colours whatever the
/// theme — the games' art sets the tone.
///
/// Laid out on a canvas 720 units tall and as wide as the screen's aspect
/// needs, then scaled to fill, so it reads the same on a laptop and a TV.
/// </summary>
internal sealed partial class BigPictureWindow : Window
{
    const double DesignH = 720;
    const double Inset = 72;                // left edge of the text and the first tile
    const double TileGap = 26;
    const double RowTop = 44;               // room over the tiles to grow and glow
    const double RowBottom = 30;            // under the names
    const double LogoW = 600, LogoH = 140;
    const int HeroMaxPx = 1920;             // Steam's 1x hero; upscaling past it only costs memory
    const int ArtCacheSize = 36;
    const string SortSetting = "bigpicture_sort";

    static readonly Easing Out = new CubicEaseOut();
    static readonly IBrush Ink = new SolidColorBrush(Color.Parse("#0B0D12"));
    static readonly IBrush Soft = new SolidColorBrush(Color.FromArgb(200, 255, 255, 255));
    static readonly IBrush Faint = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255));
    static readonly IBrush ChipHover = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));

    readonly BigPictureStyle _style;
    readonly ControllerScheme _scheme;
    readonly BigPictureContent _content;
    readonly LibraryViewModel _library;
    readonly AppServices _services;
    readonly CoverCache _covers;
    readonly HeroArtService _heroArt;
    readonly double _designW;
    readonly double _pixelScale;            // device pixels per design unit, for decoding art
    readonly int _heroPx;
    readonly Viewbox _root;
    readonly Grid _stage;
    readonly Panel _backdrop = new();
    readonly StackPanel _info = new() { Spacing = 18 };
    readonly Border _logoHost = new() { Height = LogoH, MaxWidth = LogoW, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock _store = new();
    readonly TextBlock _meta = new();
    readonly TextBlock _playText = new() { FontSize = 20, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
    readonly Avalonia.Controls.Shapes.Path _playGlyph = new() { VerticalAlignment = VerticalAlignment.Center };
    // Its colour is set here, not where the tiles layout places it: the list homes place it themselves.
    readonly TextBlock _hint = new() { FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Foreground = Faint };
    readonly TextBlock _noResults = new() { FontSize = 30, FontWeight = FontWeight.Bold, IsVisible = false };
    readonly Canvas _strip = new();
    readonly List<BigPictureTile> _tiles = new();
    readonly StackPanel _tabRow = new() { Orientation = Orientation.Horizontal, Spacing = 4 };
    readonly List<(Border Chip, BigPictureShelf Shelf)> _chips = new();
    readonly Border _searchChip;
    readonly TextBlock _searchText = new() { FontSize = 15, FontWeight = FontWeight.SemiBold, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _sortText = new() { FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _count = new();
    readonly TextBlock _clock = new();
    readonly Border _toast;
    readonly TextBlock _toastText = new();
    readonly Ellipse _toastDot = new() { Width = 9, Height = 9 };
    readonly DispatcherTimer _clockTimer;
    readonly TileStrip _layout;
    readonly Dictionary<string, Task<Bitmap?>> _art = new();
    readonly LinkedList<string> _artOrder = new();
    readonly Dictionary<string, Task<LogoLook?>> _logos = new();

    Control? _tabsHost;
    IShelfListHome? _listHome;              // the Xbox 360 blades or the PS3 bar; null for the tiles
    XmbHome? _xmb;
    int _bladeShown = int.MinValue;         // which blade is open, for which way the next slides in
    List<BigPictureShelf> _shelves;
    BigPictureShelf _current;
    int _shelfIndex;                        // the tab to go back to when a search is cleared
    BigPictureSort _sort;
    IReadOnlyList<GameItemViewModel> _games = Array.Empty<GameItemViewModel>();
    TileFocus _focus = new(0);
    double _offset;
    int _backdropToken, _infoToken, _toastToken, _rowToken;
    bool _ready, _busy, _dismissing;

    public BigPictureWindow(Window owner, BigPictureContent content, LibraryViewModel library, AppServices services)
    {
        _style = BigPictureStyle.Find(services.Settings.BigPictureTheme);
        _scheme = ControllerScheme.Find(services.Settings.ControllerScheme);
        _content = content;
        _library = library;
        _services = services;
        _covers = services.Covers;
        _heroArt = services.HeroArt;
        _sort = BigPictureSorts.Parse(services.Settings.Get(SortSetting));
        _shelves = BuildShelves();
        _current = _shelves[0];

        // Full screen on whichever monitor Cogas is on.
        var screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        var bounds = screen?.Bounds ?? new PixelRect(0, 0, 1920, 1080);
        var scaling = screen?.Scaling is > 0 ? screen.Scaling : 1;
        _designW = Math.Max(DesignH * 4 / 3, DesignH * bounds.Width / Math.Max(1, bounds.Height));
        _pixelScale = bounds.Height / DesignH;
        _heroPx = Math.Min(HeroMaxPx, bounds.Width);

        _layout = new TileStrip(BigPictureTile.Size, TileGap, _designW, Inset);

        Title = "Cogas — Big Picture";
        SystemDecorations = SystemDecorations.None;
        ShowInTaskbar = false;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = bounds.Position;
        Width = bounds.Width / scaling;
        Height = bounds.Height / scaling;
        WindowState = WindowState.FullScreen;
        // Opaque: a see-through window this size makes the compositor blend the
        // whole screen on every frame, which is what made switching games stutter.
        Background = new SolidColorBrush(_style.Ink);
        if (_style.Font != null) FontFamily = _style.Font;

        _toast = Toast();
        _searchChip = SearchChip();
        _stage = new Grid
        {
            Width = _designW, Height = DesignH,
            Background = new SolidColorBrush(_style.Ink),
            ClipToBounds = true,
        };
        bool anything = content.Playable.Count + content.NotInstalled.Count > 0;
        if (_style.Layout == BigPictureLayout.Blades)
        {
            // The dashboard behind; the game's art lives in the blade's pane instead.
            _stage.Children.Add(BladesHome.Backdrop());
            _stage.Children.Add(StatusBar());
            if (!anything) _stage.Children.Add(Empty(content.LibraryEmpty));
            else
            {
                _logoHost.Height = 70;
                _logoHost.MaxWidth = 380;
                _info.Spacing = 12;
                var blades = new BladesHome(_backdrop, Info(), _hint,
                    openShelf: i => { if (_ready && !_busy) SetShelf(i, Focused, rise: false); },
                    pointRow: PointAt,
                    clickRow: ClickRow);
                _listHome = blades;
                _stage.Children.Add(blades);
            }
        }
        else if (_style.Layout == BigPictureLayout.CrossBar)
        {
            // The sky, the wave and the game's faint art are all the XMB's own.
            _xmb = new XmbHome(_designW, _backdrop, _hint, XmbThumb, XmbSubtitle,
                openShelf: i => { if (_ready && !_busy) SetShelf(i, Focused, rise: false); },
                clickRow: ClickRow);
            _stage.Children.Add(_xmb);
            _stage.Children.Add(StatusBar());
            if (anything) _listHome = _xmb;
            else _stage.Children.Add(Empty(content.LibraryEmpty));
        }
        else
        {
            _stage.Children.Add(_backdrop);
            _stage.Children.Add(Scrims());
            _stage.Children.Add(StatusBar());
            if (!anything)
            {
                _stage.Children.Add(Empty(content.LibraryEmpty));
            }
            else
            {
                _tabsHost = Tabs();
                _stage.Children.Add(_tabsHost);
                _stage.Children.Add(Info());
                _stage.Children.Add(NoResults());
                _stage.Children.Add(_strip);
                ConfigureStrip();
            }
        }
        _stage.Children.Add(NowPlaying());
        _stage.Children.Add(_toast);
        _stage.PointerWheelChanged += OnWheel;

        // Focusable, so the arrow keys come here rather than moving focus around.
        _root = new Viewbox
        {
            Stretch = Stretch.Uniform,
            Focusable = true,
            Child = _stage,
            Opacity = 0,
        };
        RenderOptions.SetTextRenderingMode(_root, TextRenderingMode.Antialias);
        Content = _root;

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => Tick();
        Tick();

        HookInput();
        HookSessions();
        Opened += (_, _) =>
        {
            Activate();
            _root.Focus();
            _clockTimer.Start();
            Dispatcher.UIThread.Post(Enter, DispatcherPriority.Background);
        };
        Closed += (_, _) => _clockTimer.Stop();

        if (anything)
        {
            // Nothing installed, but owned games: open on those rather than an empty row.
            var start = _shelves[0].Games.Count > 0 ? 0 : _shelves.Count - 1;
            SetShelf(start, content.Selected, rise: false);
        }
        else
        {
            AddSlide(EmptyBackdrop());
        }
    }

    List<BigPictureShelf> BuildShelves() =>
        BigPictureShelf.Build(_content.Playable, _content.Collections, _content.NotInstalled, _sort);

    GameItemViewModel? Focused => _focus.Index >= 0 && _focus.Index < _games.Count ? _games[_focus.Index] : null;

    // ---- the screen ----

    /// <summary>Keeps the text readable over any art: dark from the left, the bottom and a little from the top.</summary>
    static Control Scrims()
    {
        static IBrush Fade(RelativePoint from, RelativePoint to, params (byte A, double At)[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = from, EndPoint = to };
            foreach (var (a, at) in stops) brush.GradientStops.Add(new GradientStop(Color.FromArgb(a, 8, 10, 16), at));
            return brush;
        }
        var rel = RelativeUnit.Relative;
        return new Grid
        {
            IsHitTestVisible = false,
            Children =
            {
                new Border { Background = Fade(new(0, 0, rel), new(1, 0, rel), (225, 0), (150, 0.35), (0, 0.7)) },
                new Border { Background = Fade(new(0, 0, rel), new(0, 1, rel), (0, 0.45), (170, 0.72), (245, 1)) },
                new Border { Background = Fade(new(0, 0, rel), new(0, 1, rel), (160, 0), (0, 0.2)) },
            }
        };
    }

    /// <summary>The console's status bar, top right: the sort, the count, the time and a way out.</summary>
    Control StatusBar()
    {
        _clock.FontSize = 18;
        _clock.FontWeight = FontWeight.SemiBold;
        _clock.Foreground = Brushes.White;
        _clock.VerticalAlignment = VerticalAlignment.Center;
        _count.FontSize = 15;
        _count.Foreground = Faint;
        _count.VerticalAlignment = VerticalAlignment.Center;

        var close = RoundButton(new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 L10,10 M10,0 L0,10"),
            Stroke = Soft, StrokeThickness = 1.8,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        }, 34, Dismiss);
        ToolTip.SetTip(close, "Leave Big Picture (Esc)");

        _sortText.Foreground = Soft;
        var sort = new Border
        {
            Padding = new Thickness(12, 5, 14, 6), CornerRadius = new CornerRadius(15),
            Background = ChipHover, Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children =
                {
                    // Two arrows, up and down: "order".
                    new Avalonia.Controls.Shapes.Path
                    {
                        Data = Geometry.Parse("M3.5,0 L7,4 H4.5 V12 H2.5 V4 H0 Z M12.5,14 L9,10 H11.5 V2 H13.5 V10 H16 Z"),
                        Fill = Soft, VerticalAlignment = VerticalAlignment.Center,
                    },
                    _sortText,
                }
            },
        };
        ToolTip.SetTip(sort, "Change the order (Ctrl+S, or X on a controller)");
        sort.PointerPressed += (_, e) => { e.Handled = true; CycleSort(); };
        _sortText.Text = _sort.Label();

        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 22, 30, 0),
            Children =
            {
                sort,
                new PathIcon
                {
                    Data = Glyph("IconLibrary"), Width = 16, Height = 16,
                    Foreground = Soft, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
                },
                _count,
                new Border { Width = 1, Height = 18, Background = Faint, Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center },
                _clock,
                close,
            }
        };
    }

    /// <summary>A round, translucent button that brightens under the pointer.</summary>
    static Border RoundButton(Control content, double size, Action onClick)
    {
        var button = new Border
        {
            Width = size, Height = size,
            CornerRadius = new CornerRadius(size / 2),
            Background = ChipHover,
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
        button.PointerEntered += (_, _) => button.Background = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255));
        button.PointerExited += (_, _) => button.Background = ChipHover;
        button.PointerPressed += (_, e) => { e.Handled = true; onClick(); };
        return button;
    }

    static Geometry? Glyph(string key) =>
        Application.Current?.TryGetResource(key, null, out var g) == true ? g as Geometry : null;

    void Tick()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("t", CultureInfo.CurrentCulture);
        TickNowPlaying();
        // The XMB's sky follows the clock; once a minute is plenty.
        if (now.Second == 0) _xmb?.Paint(now);
    }

    /// <summary>
    /// A game's wide icon for the XMB: Steam's landscape header where there is
    /// one, else its cover, else its exe's icon — the last sitting in the frame
    /// rather than filling it.
    /// </summary>
    async Task<(Bitmap? Image, bool Fill)> XmbThumb(GameItemViewModel game)
    {
        var art = await _heroArt.ForAsync(game, searchSteam: false);
        if (art.Header != null && await _covers.GetAsync(art.Header) is { } header) return (header, true);
        var cover = game.Cover ?? await _covers.GetAsync(game.EffectiveCoverUrl);
        if (cover != null) return (cover, true);
        return ((await _heroArt.IconAsync(game))?.Image, false);
    }

    /// <summary>The line under the focused game: its store, when it was played, for how long.</summary>
    string XmbSubtitle(GameItemViewModel game)
    {
        var parts = new List<string>
        {
            (game.Installed ? BigPictureShelf.StoreOf(game) : BigPictureShelf.InstallStoreOf(game)).DisplayName(),
        };
        var played = Latest(game.LastPlayedUtc, game.Item.StoreLastPlayedUtc);
        if (!game.Installed) parts.Add("Not installed");
        parts.Add(played != null ? "Played " + RelativeTime.Describe(played) : "Never played");
        if (Playtime.Badge(game.PlaytimeMinutes) is { Length: > 0 } hours) parts.Add(hours);
        return string.Join("  ·  ", parts);
    }

    /// <summary>
    /// The tabs across the top left: a search while one is typed, then All,
    /// Recently played, each store, each collection, the commonest genres and
    /// Not installed. The strip scrolls sideways when there are more than fit
    /// beside the status bar.
    /// </summary>
    Control Tabs()
    {
        RebuildTabs();
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            // Chip text lines up with the logo and the first tile.
            Margin = new Thickness(Inset - 14, 20, 0, 0),
            MaxWidth = Math.Max(300, _designW - Inset - 480),
            Content = _tabRow,
        };
    }

    void RebuildTabs()
    {
        _tabRow.Children.Clear();
        _chips.Clear();
        _tabRow.Children.Add(_searchChip);
        ShelfKind? previous = null;
        for (int i = 0; i < _shelves.Count; i++)
        {
            var shelf = _shelves[i];
            // A faint dot where one kind of tab gives way to the next.
            if (previous != null && shelf.Kind != previous && shelf.Kind != ShelfKind.Recent)
                _tabRow.Children.Add(new Ellipse { Width = 4, Height = 4, Fill = Faint, Margin = new Thickness(8, 0), VerticalAlignment = VerticalAlignment.Center });
            previous = shelf.Kind;

            var index = i;
            var chip = new Border
            {
                Padding = new Thickness(14, 6, 14, 7),
                CornerRadius = new CornerRadius(_style.TabCorner),
                Cursor = new Cursor(StandardCursorType.Hand),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = shelf.Name, FontSize = 15, FontWeight = FontWeight.SemiBold },
            };
            ToolTip.SetTip(chip, i == 0
                ? string.Create(CultureInfo.CurrentCulture, $"{shelf.Games.Count} games")
                : string.Create(CultureInfo.CurrentCulture, $"{shelf.Games.Count} games  ·  click again or Backspace for All"));
            chip.PointerEntered += (_, _) => { if (!IsOn(shelf)) chip.Background = ChipHover; };
            chip.PointerExited += (_, _) => { if (!IsOn(shelf)) chip.Background = Brushes.Transparent; };
            chip.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                if (!_ready || _busy) return;
                // Clicking the tab that is on turns it off again, back to everything.
                SetShelf(IsOn(shelf) ? 0 : index, Focused, rise: true);
            };
            _chips.Add((chip, shelf));
            _tabRow.Children.Add(chip);
        }
        PaintChips();
    }

    bool IsOn(BigPictureShelf shelf) => ReferenceEquals(shelf, _current);

    void PaintChips()
    {
        foreach (var (chip, shelf) in _chips)
        {
            var on = IsOn(shelf);
            chip.Background = on ? _style.Accent : Brushes.Transparent;
            if (chip.Child is TextBlock t) t.Foreground = on ? _style.OnAccent : Soft;
            if (on) chip.BringIntoView();
        }
        _searchChip.IsVisible = _current.Kind == ShelfKind.Search;
    }

    /// <summary>The white tab that stands for what is being typed.</summary>
    Border SearchChip()
    {
        var chip = new Border
        {
            Padding = new Thickness(12, 6, 14, 7),
            CornerRadius = new CornerRadius(16),
            Background = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
            IsVisible = false,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children =
                {
                    new PathIcon { Data = Glyph("IconSearch"), Width = 13, Height = 13, Foreground = Ink, VerticalAlignment = VerticalAlignment.Center },
                    _searchText,
                }
            },
        };
        ToolTip.SetTip(chip, "Backspace to edit  ·  Esc to clear");
        return chip;
    }

    /// <summary>Top left: the focused game's logo (or its name), where it launches from, Play and Details.</summary>
    Control Info()
    {
        _store.FontSize = 12;
        _store.FontWeight = FontWeight.Bold;
        _store.LetterSpacing = 1.6;
        _store.Foreground = Brushes.White;
        _meta.FontSize = 16;
        _meta.Foreground = Soft;
        _meta.VerticalAlignment = VerticalAlignment.Center;
        _hint.Foreground = Faint;
        _playText.Foreground = _style.OnAccent;
        _playGlyph.Fill = _style.OnAccent;

        var play = new Border
        {
            Height = 54,
            Padding = new Thickness(28, 0, 34, 0),
            CornerRadius = new CornerRadius(_style.ButtonCorner),
            Background = _style.Accent,
            Cursor = new Cursor(StandardCursorType.Hand),
            BoxShadow = new BoxShadows(new BoxShadow { Color = Color.FromArgb(90, 0, 0, 0), Blur = 16, OffsetY = 4 }),
            RenderTransformOrigin = RelativePoint.Center,
            Transitions = new Transitions { new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(140), Easing = Out } },
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center,
                Children = { _playGlyph, _playText },
            },
        };
        play.PointerEntered += (_, _) => play.RenderTransform = TransformOperations.Parse("scale(1.05)");
        play.PointerExited += (_, _) => play.RenderTransform = TransformOperations.Parse("scale(1)");
        play.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            if (e.GetCurrentPoint(play).Properties.IsLeftButtonPressed) Play(_focus.Index);
        };

        var details = RoundButton(new PathIcon
        {
            Data = Glyph("IconInfo"), Width = 20, Height = 20, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        }, 54, OpenDetails);
        ToolTip.SetTip(details, "Details (Up, or Y on a controller)");

        _info.Children.Add(_logoHost);
        _info.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            Children =
            {
                new Border
                {
                    Padding = new Thickness(9, 3, 9, 4), CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = _store,
                },
                _meta,
            }
        });
        _info.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 8, 0, 0),
            Children = { play, details },
        });
        _info.HorizontalAlignment = HorizontalAlignment.Left;
        if (_style.Layout != BigPictureLayout.Tiles) return _info;   // the list homes place it, or do without
        // In the tiles layout the hint rides beside Play; the blades put it along the blade's foot.
        ((StackPanel)_info.Children[^1]).Children.Add(new Border { Width = 8 });
        ((StackPanel)_info.Children[^1]).Children.Add(_hint);
        _info.VerticalAlignment = VerticalAlignment.Top;
        _info.Margin = new Thickness(Inset, 96, 0, 0);
        return _info;
    }

    /// <summary>Where the info goes when a search finds nothing.</summary>
    Control NoResults()
    {
        _noResults.Foreground = Brushes.White;
        _noResults.Margin = new Thickness(Inset, 170, 0, 0);
        _noResults.HorizontalAlignment = HorizontalAlignment.Left;
        _noResults.VerticalAlignment = VerticalAlignment.Top;
        return _noResults;
    }

    void ConfigureStrip()
    {
        _strip.Height = RowTop + BigPictureTile.Height0 + RowBottom;
        _strip.HorizontalAlignment = HorizontalAlignment.Left;
        _strip.VerticalAlignment = VerticalAlignment.Bottom;
        _strip.RenderTransform = At(0, 0);
    }

    void SetShelf(int index, GameItemViewModel? keep, bool rise)
    {
        _shelfIndex = Math.Clamp(index, 0, _shelves.Count - 1);
        _query = "";
        ShowShelf(_shelves[_shelfIndex], keep, rise);
    }

    /// <summary>
    /// Shows one tab's games: the row is rebuilt, and focus lands on the game that
    /// had it if this tab has it too, else on the first.
    /// </summary>
    void ShowShelf(BigPictureShelf shelf, GameItemViewModel? keep, bool rise)
    {
        _current = shelf;
        _games = shelf.Games;
        var start = keep != null ? Math.Max(0, IndexOf(_games, keep)) : 0;
        _focus = new TileFocus(_games.Count, start);
        _count.Text = shelf.Kind == ShelfKind.Search
            ? (_games.Count == 1 ? "1 result" : string.Create(CultureInfo.CurrentCulture, $"{_games.Count} results"))
            : (_games.Count == 1 ? "1 game" : string.Create(CultureInfo.CurrentCulture, $"{_games.Count} games"));
        _searchText.Text = _query;

        if (_listHome != null)
        {
            // A search opens as a shelf of its own, in front of the others.
            int blade = shelf.Kind == ShelfKind.Search ? -1 : _shelfIndex;
            int direction = _bladeShown == int.MinValue || blade == _bladeShown ? 0 : blade > _bladeShown ? 1 : -1;
            _bladeShown = blade;
            _listHome.SetShelves(_shelves, blade,
                shelf.Kind == ShelfKind.Search ? $"“{_query}”" : shelf.Name, _count.Text, direction);
            _listHome.SetList(_games, _games.Count == 0 ? $"Nothing matches “{_query}”" : null);
            _info.IsVisible = _games.Count > 0;
            if (_games.Count == 0) ClearArt();
            if (_focus.Index >= 0) Show(_focus.Index, follow: true);
            return;
        }

        PaintChips();
        BuildRow();

        // Jump, don't glide: the row is a new one, not the old one moving.
        _strip.Transitions = null;
        _offset = _layout.Follow(_focus.Index, 0, _tiles.Count);
        _strip.RenderTransform = At(-_offset, 0);
        Dispatcher.UIThread.Post(() => _strip.Transitions = new Transitions
        {
            new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = Out },
        }, DispatcherPriority.Background);

        _noResults.IsVisible = _games.Count == 0;
        _info.IsVisible = _games.Count > 0;
        if (_games.Count == 0) _noResults.Text = $"Nothing matches “{_query}”";

        if (_focus.Index >= 0) Show(_focus.Index, follow: false);
        if (rise) Rise(start: 0, step: 22);
    }

    static int IndexOf(IReadOnlyList<GameItemViewModel> games, GameItemViewModel game)
    {
        for (int i = 0; i < games.Count; i++) if (ReferenceEquals(games[i], game)) return i;
        return -1;
    }

    /// <summary>The row of tiles along the bottom, on a canvas that slides to scroll.</summary>
    void BuildRow()
    {
        ++_rowToken;
        _strip.Children.Clear();
        _tiles.Clear();
        for (int i = 0; i < _games.Count; i++)
        {
            var index = i;
            var game = _games[i];
            var tile = new BigPictureTile(game, _style)
            {
                Opacity = 0,
                RenderTransform = At(0, 30),
            };
            Canvas.SetLeft(tile, _layout.X(i));
            Canvas.SetTop(tile, RowTop);
            tile.PointerEntered += (_, _) => PointAt(index);
            tile.PointerMoved += (_, _) => PointAt(index);
            tile.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                if (e.GetCurrentPoint(tile).Properties.IsLeftButtonPressed) Play(index);
            };
            _tiles.Add(tile);
            _strip.Children.Add(tile);
            _ = tile.LoadArt(_covers, _heroArt);
        }
        _strip.Width = Math.Max(_designW, _layout.ContentWidth(_games.Count));
    }

    /// <summary>Nothing to play or install: a calm screen that says why.</summary>
    static Control Empty(bool libraryEmpty)
    {
        return new StackPanel
        {
            Spacing = 14, MaxWidth = 620,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(Inset, 0, 0, 0),
            Children =
            {
                new PathIcon
                {
                    Data = Glyph("IconLibrary"), Width = 48, Height = 48,
                    Foreground = Soft, HorizontalAlignment = HorizontalAlignment.Left,
                },
                new TextBlock
                {
                    Text = libraryEmpty ? "Your library is empty" : "Nothing installed to play",
                    FontSize = 42, FontWeight = FontWeight.Bold, Foreground = Brushes.White,
                },
                new TextBlock
                {
                    Text = libraryEmpty
                        ? "Cogas hasn't found any games yet. Rescan, or add one from the library."
                        : "Big Picture shows the games you can start. Install one from its store and it appears here.",
                    FontSize = 18, LineHeight = 27, TextWrapping = TextWrapping.Wrap, Foreground = Soft,
                },
            }
        };
    }

    static Control EmptyBackdrop() => new Border
    {
        Background = new RadialGradientBrush
        {
            Center = new RelativePoint(0.75, 0.3, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.75, 0.3, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(0.8, RelativeUnit.Relative),
            RadiusY = new RelativeScalar(0.9, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Color.Parse("#26344F"), 0), new GradientStop(Color.Parse("#0B0D12"), 1) },
        },
    };

    // ---- art ----

    /// <summary>
    /// Backdrops and logos, decoded to the size they are drawn at and kept for the
    /// few dozen games most recently seen, so going back and forth is instant and
    /// a long browse does not hold every hero in memory.
    /// </summary>
    Task<Bitmap?> Art(string? source, int width)
    {
        if (string.IsNullOrEmpty(source)) return Task.FromResult<Bitmap?>(null);
        var key = string.Create(CultureInfo.InvariantCulture, $"{width}|{source}");
        if (_art.TryGetValue(key, out var hit))
        {
            _artOrder.Remove(key);
            _artOrder.AddLast(key);
            return hit;
        }
        var task = _covers.DecodeAsync(source, width);
        _art[key] = task;
        _artOrder.AddLast(key);
        while (_artOrder.Count > ArtCacheSize)
        {
            _art.Remove(_artOrder.First!.Value);
            _artOrder.RemoveFirst();
        }
        return task;
    }

    int LogoPx => Math.Min(1280, (int)Math.Ceiling(LogoW * _pixelScale));

    /// <summary>
    /// A logo worth drawing: not one of the near-empty placeholders Steam serves
    /// for some apps (which would leave the game nameless), and marked dark when
    /// it would disappear against the backdrop. Null means "write the title".
    /// </summary>
    Task<LogoLook?> Logo(string? source)
    {
        if (string.IsNullOrEmpty(source)) return Task.FromResult<LogoLook?>(null);
        if (_logos.TryGetValue(source, out var hit)) return hit;
        // Only ever a screenful of neighbours is needed; start over rather than hoard.
        if (_logos.Count >= ArtCacheSize) _logos.Clear();
        var task = Inspect(Art(source, LogoPx));
        _logos[source] = task;
        return task;

        static async Task<LogoLook?> Inspect(Task<Bitmap?> load)
        {
            var bitmap = await load;
            if (bitmap == null) return null;
            var look = await Task.Run(() => LogoLook.Of(bitmap));
            return look.Blank ? null : look;
        }
    }

    /// <summary>Starts decoding the neighbours' art, so the next step lands on a ready backdrop.</summary>
    async void Prefetch(int index)
    {
        var games = _games;
        foreach (var d in new[] { 1, -1, 2, -2 })
        {
            var i = index + d;
            if (i < 0 || i >= games.Count) continue;
            var art = await _heroArt.ForAsync(games[i]);
            if (_dismissing || !ReferenceEquals(games, _games)) return;
            if (art.Heroes.Count > 0) _ = Art(art.Heroes[0], _heroPx);
            _ = Logo(art.Logo);
        }
    }

    // ---- focus ----

    void Show(int index, bool follow)
    {
        if (index < 0 || index >= _games.Count) return;
        _listHome?.SetFocus(index);
        for (int i = 0; i < _tiles.Count; i++) _tiles[i].SetFocused(i == index);
        if (follow && _listHome == null) ScrollTo(_layout.Follow(index, _offset, _tiles.Count));
        ShowBackdrop(index);
        ShowInfo(index);
        Prefetch(index);
    }

    void ScrollTo(double offset)
    {
        _offset = offset;
        _strip.RenderTransform = At(-offset, 0);
    }

    /// <summary>
    /// The new game's backdrop fades in over the old one: the first hero banner
    /// that loads (see <see cref="HeroArtService"/> for the order); or its cover
    /// decoded tiny and stretched, which blurs it for free; or its exe's icon,
    /// large, on the icon's own colour; or, with nothing at all, its platform colours.
    /// </summary>
    async void ShowBackdrop(int index)
    {
        int token = ++_backdropToken;
        var game = _games[index];
        var art = await _heroArt.ForAsync(game);
        if (token != _backdropToken || _dismissing) return;
        foreach (var source in art.Heroes)
        {
            var hero = await Art(source, _heroPx);
            if (token != _backdropToken || _dismissing) return;
            if (hero != null) { AddSlide(new Image { Source = hero, Stretch = Stretch.UniformToFill }); return; }
        }

        var blur = await Art(art.Cover ?? game.EffectiveCoverUrl, 36);
        if (token != _backdropToken || _dismissing) return;
        if (blur != null)
        {
            var image = new Image { Source = blur, Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapInterpolationMode(image, BitmapInterpolationMode.HighQuality);
            AddSlide(new Grid { Children = { image, new Border { Background = new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)) } } });
            return;
        }

        // Behind the XMB's wave a giant faded icon is only noise: the sky is enough.
        if (_style.Layout == BigPictureLayout.CrossBar)
        {
            AddSlide(new Panel());
            return;
        }
        var icon = await _heroArt.IconAsync(game);
        if (token != _backdropToken || _dismissing) return;
        if (icon != null)
        {
            // Full screen it sits large off to the right; in a blade's art box it is centred.
            bool small = _style.Layout == BigPictureLayout.Blades;
            var big = BigPictureTile.IconImage(icon, small ? 150 : 400);
            big.Opacity = small ? 0.9 : 0.5;
            if (!small)
            {
                big.HorizontalAlignment = HorizontalAlignment.Right;
                big.VerticalAlignment = VerticalAlignment.Top;
                big.Margin = new Thickness(0, 70, 110, 0);
            }
            AddSlide(new Grid { Children = { new Border { Background = icon.Ground() }, big } });
            return;
        }
        AddSlide(new Grid
        {
            Children =
            {
                new Border { Background = game.TileBrush },
                new Border { Background = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)) },
            }
        });
    }

    /// <summary>An empty search leaves no game to show art for.</summary>
    void ClearArt()
    {
        ++_backdropToken;
        _backdrop.Children.Clear();
    }

    /// <summary>
    /// A plain cross-fade. The zoom the widget does reads well on its small panel,
    /// but over a whole screen it is a full-resolution rescale every frame.
    /// </summary>
    void AddSlide(Control content)
    {
        var slide = new Panel { Opacity = 0, Children = { content } };
        _backdrop.Children.Add(slide);
        Dispatcher.UIThread.Post(() =>
        {
            slide.Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = Out },
            };
            slide.Opacity = 1;
        }, DispatcherPriority.Render);
        // Once it has faded in, the ones under it can go.
        Later(260, () =>
        {
            while (_backdrop.Children.Count > 1 && _backdrop.Children[0] != slide) _backdrop.Children.RemoveAt(0);
        });
    }

    /// <summary>The logo, store, meta line and the right button slide in for the new game.</summary>
    async void ShowInfo(int index)
    {
        int token = ++_infoToken;
        var game = _games[index];
        // The old game stays up until the new logo is ready, so they swap in one go.
        var art = await _heroArt.ForAsync(game);
        if (token != _infoToken || _dismissing) return;
        var logo = await Logo(art.Logo);
        if (token != _infoToken || _dismissing) return;
        _store.Text = (game.Installed ? BigPictureShelf.StoreOf(game) : BigPictureShelf.InstallStoreOf(game))
            .DisplayName().ToUpperInvariant();
        _meta.Text = MetaLine(game, index);
        SetPrimary(game);
        _info.Transitions = null;
        _info.Opacity = 0;
        _info.RenderTransform = At(-14, 0);
        _logoHost.Child = logo is { } l
            ? new Image
            {
                Source = l.Image, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
                // A black wordmark would vanish into the dark scrim; a soft light
                // halo keeps it legible. Only for those: an effect costs a redraw.
                Effect = l.Dark
                    ? new DropShadowEffect { BlurRadius = 26, OffsetX = 0, OffsetY = 0, Opacity = 0.85, Color = Colors.White }
                    : null,
            }
            : new TextBlock
            {
                Text = game.Title,
                FontSize = 56, FontWeight = FontWeight.ExtraBold, LetterSpacing = -0.5,
                Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
                TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 62,
                VerticalAlignment = VerticalAlignment.Bottom,
            };
        Dispatcher.UIThread.Post(() =>
        {
            if (token != _infoToken) return;
            _info.Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200), Easing = Out },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(260), Easing = Out },
            };
            _info.Opacity = 1;
            _info.RenderTransform = At(0, 0);
        }, DispatcherPriority.Render);
    }

    /// <summary>Play for an installed game, Install for one that is only owned.</summary>
    void SetPrimary(GameItemViewModel game)
    {
        _playText.Text = game.Installed ? "Play" : "Install";
        _playGlyph.Data = game.Installed ? Geometry.Parse("M0,0 L13,7.5 L0,15 Z") : Glyph("IconDownload");
        _playGlyph.Width = _playGlyph.Height = double.NaN;
        if (!game.Installed) { _playGlyph.Width = 16; _playGlyph.Height = 16; _playGlyph.Stretch = Stretch.Uniform; }
        else _playGlyph.Stretch = Stretch.None;
        UpdateHint();
    }

    /// <summary>"Played 3 days ago · 12 h · 1 of 84": when, how much, and where in the row.</summary>
    string MetaLine(GameItemViewModel game, int index)
    {
        var parts = new List<string>();
        var played = Latest(game.LastPlayedUtc, game.Item.StoreLastPlayedUtc);
        if (!game.Installed) parts.Add("Not installed");
        parts.Add(played != null ? "Played " + RelativeTime.Describe(played) : game.Installed ? "Installed" : "Never played");
        if (Playtime.Badge(game.PlaytimeMinutes) is { Length: > 0 } hours) parts.Add(hours);
        parts.Add(string.Create(CultureInfo.CurrentCulture, $"{index + 1} of {_games.Count}"));
        return string.Join("  ·  ", parts);
    }

    static DateTime? Latest(DateTime? a, DateTime? b) => a == null ? b : b == null ? a : a > b ? a : b;

    // ---- motion ----

    /// <summary>The screen fades up, then the tiles rise into place.</summary>
    void Enter()
    {
        _root.Transitions = new Transitions
        {
            new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(260) },
        };
        _root.Opacity = 1;
        var settled = Rise(start: 180, step: 40);
        Later(settled, () => _ready = true);
    }

    /// <summary>
    /// The tiles rise one after another, the ones in view first and the rest all
    /// at once behind them. Returns roughly when the last one in view has landed.
    /// </summary>
    int Rise(int start, int step)
    {
        int token = _rowToken, shown = 0;
        for (int i = 0; i < _tiles.Count; i++)
        {
            var tile = _tiles[i];
            bool inView = _layout.X(i) - _offset < _designW;
            int delay = inView ? start + shown++ * step : start + shown * step;
            Later(delay, () =>
            {
                if (token != _rowToken) return;
                tile.Transitions = new Transitions
                {
                    new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(240) },
                    new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(320), Easing = Out },
                };
                tile.Opacity = 1;
                tile.RenderTransform = At(0, 0);
            });
        }
        return start + shown * step + 200;
    }

    /// <summary>One-shot delay that does nothing once the screen is on its way out.</summary>
    void Later(int ms, Action a) =>
        DispatcherTimer.RunOnce(() => { if (!_dismissing) a(); }, TimeSpan.FromMilliseconds(ms));

    public void Dismiss()
    {
        if (_dismissing) return;
        _dismissing = true;
        _clockTimer.Stop();
        _root.Transitions = new Transitions
        {
            new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(200) },
        };
        _root.Opacity = 0;
        DispatcherTimer.RunOnce(() => { try { Close(); } catch { } }, TimeSpan.FromMilliseconds(230));
    }

    static TransformOperations At(double x, double y) =>
        TransformOperations.Parse(string.Create(CultureInfo.InvariantCulture, $"translate({x:0.##}px,{y:0.##}px)"));
}
