using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Cogas.Models;
using Cogas.ViewModels;

namespace Cogas.Views;

/// <summary>One button along the bottom of the details panel.</summary>
internal sealed record DetailAction(string Label, string Glyph, Action Run);

/// <summary>
/// Big Picture's details panel: everything Cogas knows about one game, over a
/// darkened backdrop — how long it has been played and by whose count, what
/// critics and players make of it, achievement progress, Steam's description,
/// tags and developer — with its actions along the bottom. Left/Right move
/// between the actions, Enter runs one; the window closes the panel on Esc,
/// Down or B. What is fetched on opening (the Steam page, achievements) is
/// bound, so it fills in as it arrives rather than holding the panel up.
/// </summary>
internal sealed class BigPictureDetails : Grid
{
    static readonly IBrush Soft = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255));
    static readonly IBrush Faint = new SolidColorBrush(Color.FromArgb(140, 255, 255, 255));
    static readonly IBrush Card = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
    static readonly IBrush Idle = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));

    readonly List<(Border Button, TextBlock Text, PathIcon Icon, DetailAction Action)> _buttons = new();
    readonly BigPictureStyle _style;
    int _focus;

    public BigPictureDetails(GameItemViewModel game, IReadOnlyList<DetailAction> actions, double inset, BigPictureStyle style)
    {
        _style = style;
        DataContext = game;
        // The game's art shows faintly through; the home screen's text is hidden
        // behind it by the window, so nothing else competes.
        Background = new SolidColorBrush(Color.FromArgb(200, 8, 10, 16));

        var left = new StackPanel { Spacing = 18, MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Left };
        left.Children.Add(new TextBlock
        {
            Text = game.Title,
            FontSize = 44, FontWeight = FontWeight.ExtraBold, LetterSpacing = -0.5,
            Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        left.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 12,
            Children =
            {
                new Border
                {
                    Padding = new Thickness(9, 3, 9, 4), CornerRadius = new CornerRadius(5),
                    Background = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = (game.Installed ? BigPictureShelf.StoreOf(game) : BigPictureShelf.InstallStoreOf(game))
                            .DisplayName().ToUpperInvariant(),
                        FontSize = 12, FontWeight = FontWeight.Bold, LetterSpacing = 1.6, Foreground = Brushes.White,
                    },
                },
                new TextBlock
                {
                    Text = StateLine(game), FontSize = 16, Foreground = Soft, VerticalAlignment = VerticalAlignment.Center,
                },
            }
        });

        // The numbers, each only when there is one.
        var stats = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var played = BigPictureSorts.LastPlayed(game);
        stats.Children.Add(Stat("PLAYTIME", game.PlaytimeText, game.HasPlaytime));
        stats.Children.Add(Stat("TIMED BY COGAS", Playtime.Text(game.Tracked.Minutes), game.HasTrackedTime));
        stats.Children.Add(Stat("LAST PLAYED", RelativeTime.Describe(played), played != DateTime.MinValue));
        // SizeText reads "33.1 GB on disk"; under an "ON DISK" label that says it twice.
        var size = game.SizeText.Replace(" on disk", "", StringComparison.Ordinal);
        stats.Children.Add(Stat("ON DISK", size, game.Installed && size.Length > 0));
        stats.Children.Add(Stat("CRITICS", nameof(GameItemViewModel.CriticScoreText), nameof(GameItemViewModel.HasCriticScore)));
        stats.Children.Add(Stat("PLAYERS", game.ReviewData?.PositivePercent is { } p ? $"{p}% positive" : "", game.ReviewData?.PositivePercent != null));
        stats.Children.Add(Stat("ACHIEVEMENTS", nameof(GameItemViewModel.AchievementText), nameof(GameItemViewModel.HasAchievements)));
        stats.Children.Add(Stat("RELEASED", nameof(GameItemViewModel.ReleaseDateText), nameof(GameItemViewModel.HasReleaseDate)));
        left.Children.Add(stats);

        var progress = new ProgressBar
        {
            Height = 6, MinHeight = 6, MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Left,
            Minimum = 0, Maximum = 100,
            Foreground = Brushes.White, Background = Idle, CornerRadius = new CornerRadius(3),
        };
        progress.Bind(Avalonia.Controls.Primitives.RangeBase.ValueProperty, new Binding(nameof(GameItemViewModel.AchievementPercent)));
        progress.Bind(IsVisibleProperty, new Binding(nameof(GameItemViewModel.HasAchievements)));
        left.Children.Add(progress);

        var description = new TextBlock
        {
            FontSize = 17, LineHeight = 26, Foreground = Soft,
            TextWrapping = TextWrapping.Wrap, MaxLines = 5, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        description.Bind(TextBlock.TextProperty, new Binding(nameof(GameItemViewModel.SteamDescription)));
        description.Bind(IsVisibleProperty, new Binding(nameof(GameItemViewModel.HasSteamDescription)));
        left.Children.Add(description);

        var developers = new TextBlock { FontSize = 14, Foreground = Faint };
        developers.Bind(TextBlock.TextProperty, new Binding(nameof(GameItemViewModel.SteamDevelopersText)) { StringFormat = "By {0}" });
        developers.Bind(IsVisibleProperty, new Binding(nameof(GameItemViewModel.HasSteamDevelopers)));
        left.Children.Add(developers);

        // Steam's tags when it has them; the store's genres otherwise.
        var tags = new ItemsControl
        {
            ItemsPanel = new FuncTemplate<Panel?>(() => new WrapPanel { Orientation = Orientation.Horizontal }),
            ItemTemplate = new FuncDataTemplate<string>((tag, _) => Chip(tag)),
        };
        tags.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(GameItemViewModel.SteamTags)));
        tags.Bind(IsVisibleProperty, new Binding(nameof(GameItemViewModel.HasSteamTags)));
        left.Children.Add(tags);
        if (game.StoreMeta?.Genres is { Count: > 0 } genres)
        {
            var genreRow = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (var g in genres) genreRow.Children.Add(Chip(g));
            genreRow.Bind(IsVisibleProperty, new Binding("!" + nameof(GameItemViewModel.HasSteamTags)));
            left.Children.Add(genreRow);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var action in actions) buttons.Children.Add(Button(action));
        left.Children.Add(buttons);

        left.Children.Add(new TextBlock
        {
            Text = "Enter to choose  ·  Left/Right to move  ·  Esc to go back",
            FontSize = 13, Foreground = Faint, Margin = new Thickness(0, 4, 0, 0),
        });

        var art = new Border
        {
            Width = 240, Height = 360, CornerRadius = new CornerRadius(14), ClipToBounds = true,
            Background = game.TileBrush,
            VerticalAlignment = VerticalAlignment.Top,
            BoxShadow = new BoxShadows(new BoxShadow { Color = Color.FromArgb(140, 0, 0, 0), Blur = 30, OffsetY = 10 }),
            Child = game.Cover is { } cover
                ? new Image { Source = cover, Stretch = Stretch.UniformToFill }
                : game.Icon is { } icon
                    ? new Image { Source = icon, Width = 128, Height = 128 }
                    : new TextBlock
                    {
                        Text = game.Initials, FontSize = 64, FontWeight = FontWeight.Bold, Foreground = Soft,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    },
        };

        var layout = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(inset, 84, inset, 40),
        };
        layout.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            Content = left,
        });
        Grid.SetColumn(art, 1);
        art.Margin = new Thickness(40, 0, 0, 0);
        layout.Children.Add(art);
        Children.Add(layout);

        Paint();
    }

    static string StateLine(GameItemViewModel game)
    {
        if (!game.Installed) return "Not installed  ·  owned";
        var parts = new List<string> { "Installed" };
        if (game.HasLaunchOptions) parts.Add("custom launch options");
        return string.Join("  ·  ", parts);
    }

    /// <summary>A fixed figure, shown only when <paramref name="show"/>.</summary>
    static Control Stat(string label, string value, bool show)
    {
        var card = StatCard(label, new TextBlock { Text = value });
        card.IsVisible = show;
        return card;
    }

    /// <summary>A figure that may arrive after the panel opens: bound to the game.</summary>
    static Control Stat(string label, string valuePath, string visiblePath)
    {
        var value = new TextBlock();
        value.Bind(TextBlock.TextProperty, new Binding(valuePath));
        var card = StatCard(label, value);
        card.Bind(IsVisibleProperty, new Binding(visiblePath));
        return card;
    }

    static Border StatCard(string label, TextBlock value)
    {
        value.FontSize = 22;
        value.FontWeight = FontWeight.SemiBold;
        value.Foreground = Brushes.White;
        return new Border
        {
            Background = Card, CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 10, 18, 12), Margin = new Thickness(0, 0, 10, 10),
            Child = new StackPanel
            {
                Spacing = 2,
                Children =
                {
                    new TextBlock { Text = label, FontSize = 11, FontWeight = FontWeight.Bold, LetterSpacing = 1.4, Foreground = Faint },
                    value,
                }
            },
        };
    }

    static Control Chip(string text) => new Border
    {
        Background = Card, CornerRadius = new CornerRadius(14),
        Padding = new Thickness(12, 5, 12, 6), Margin = new Thickness(0, 0, 8, 8),
        Child = new TextBlock { Text = text, FontSize = 14, Foreground = Soft },
    };

    Border Button(DetailAction action)
    {
        var text = new TextBlock { Text = action.Label, FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var icon = new PathIcon
        {
            Data = Application.Current?.TryGetResource(action.Glyph, null, out var g) == true ? g as Geometry : null,
            Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center,
        };
        var button = new Border
        {
            Height = 48, Padding = new Thickness(20, 0, 24, 0), CornerRadius = new CornerRadius(Math.Min(24, _style.ButtonCorner)),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { icon, text } },
        };
        var index = _buttons.Count;
        button.PointerEntered += (_, _) => { _focus = index; Paint(); };
        button.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            if (e.GetCurrentPoint(button).Properties.IsLeftButtonPressed) action.Run();
        };
        _buttons.Add((button, text, icon, action));
        return button;
    }

    public void Move(int delta)
    {
        if (_buttons.Count == 0) return;
        _focus = Math.Clamp(_focus + delta, 0, _buttons.Count - 1);
        Paint();
    }

    public void Activate()
    {
        if (_focus >= 0 && _focus < _buttons.Count) _buttons[_focus].Action.Run();
    }

    void Paint()
    {
        for (int i = 0; i < _buttons.Count; i++)
        {
            var (button, text, icon, _) = _buttons[i];
            bool on = i == _focus;
            button.Background = on ? _style.Accent : Idle;
            text.Foreground = icon.Foreground = on ? _style.OnAccent : Brushes.White;
        }
    }
}
