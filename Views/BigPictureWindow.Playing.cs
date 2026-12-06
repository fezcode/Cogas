using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using Cogas.ViewModels;

namespace Cogas.Views;

/// <summary>
/// Starting games from Big Picture, and keeping track of the one running.
///
/// Big Picture stays open behind a game it launched, the way a console's home
/// screen does, and says what is playing: a pill with the game and a clock that
/// counts from when Cogas saw its process appear. When the process goes, the
/// pill says how long the session was and fades. A game Cogas cannot watch (no
/// install folder) still gets the pill, counting from the launch.
/// </summary>
internal sealed partial class BigPictureWindow
{
    static readonly IBrush Live = new SolidColorBrush(Color.Parse("#5BE38A"));
    static readonly IBrush Done = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255));

    Border _nowPlaying = null!;
    readonly TextBlock _nowTitle = new() { FontSize = 16, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _nowLabel = new() { FontSize = 11, FontWeight = FontWeight.Bold, LetterSpacing = 1.4, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _nowClock = new() { FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
    readonly Ellipse _nowDot = new() { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center };

    string? _playingTitle;
    DateTime _playingSince;
    bool _playingEnded;
    int _playingToken;

    // ---- play / install ----

    void Play(int index)
    {
        if (!_ready || _busy || _dismissing || index < 0 || index >= _games.Count) return;
        if (_focus.Select(index)) Show(index, follow: true);
        var game = _games[index];
        if (index < _tiles.Count) _tiles[index].Pulse(Later);

        if (!game.Installed)
        {
            var store = BigPictureShelf.InstallStoreOf(game).DisplayName();
            if (_library.TryInstall(game)) ShowToast($"Asked {store} to install {game.Title}", error: false);
            else ShowToast($"Couldn't ask {store} to install {game.Title}", error: true);
            return;
        }

        _busy = true;
        ShowToast($"Starting {game.Title}…", error: false);
        // Let the pulse and the toast be seen before the launcher takes over.
        Later(240, () =>
        {
            _busy = false;
            if (_library.TryLaunch(game)) StartNowPlaying(game);
            else ShowToast($"Couldn't start {game.Title}", error: true);
        });
    }

    // ---- toast ----

    Border Toast()
    {
        _toastText.FontSize = 16;
        _toastText.FontWeight = FontWeight.SemiBold;
        _toastText.Foreground = Brushes.White;
        _toastText.VerticalAlignment = VerticalAlignment.Center;
        _toastDot.VerticalAlignment = VerticalAlignment.Center;
        return new Border
        {
            // Under the now-playing pill. The blades fill the screen below the
            // status bar, folded ones down the right edge, so there it goes in the
            // empty strip above them, centred.
            HorizontalAlignment = _style.Layout == BigPictureLayout.Blades ? HorizontalAlignment.Center : HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = _style.Layout == BigPictureLayout.Blades ? new Thickness(0, 14, 0, 0) : new Thickness(0, 128, 30, 0),
            Padding = new Thickness(16, 11, 18, 12),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(235, 22, 25, 34)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Opacity = 0,
            RenderTransform = At(0, -8),
            Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) },
                new TransformOperationsTransition { Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(220), Easing = Out },
            },
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _toastDot, _toastText } },
        };
    }

    /// <summary>A short note in the corner; errors stay a little longer.</summary>
    void ShowToast(string text, bool error)
    {
        int token = ++_toastToken;
        _toastText.Text = text;
        _toastDot.Fill = new SolidColorBrush(error ? Color.Parse("#FF5A4F") : Color.Parse("#5BE38A"));
        _toast.Opacity = 1;
        _toast.RenderTransform = At(0, 0);
        Later(error ? 3200 : 2200, () =>
        {
            if (token != _toastToken) return;
            _toast.Opacity = 0;
            _toast.RenderTransform = At(0, -8);
        });
    }

    // ---- now playing ----

    Control NowPlaying()
    {
        _nowLabel.Text = "NOW PLAYING";
        _nowLabel.Foreground = Faint;
        _nowClock.Foreground = Soft;
        _nowPlaying = new Border
        {
            // Over the blades: top left, the one corner they leave empty.
            HorizontalAlignment = _style.Layout == BigPictureLayout.Blades ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = _style.Layout == BigPictureLayout.Blades ? new Thickness(36, 14, 0, 0) : new Thickness(0, 72, 30, 0),
            Padding = new Thickness(16, 10, 18, 11),
            CornerRadius = new CornerRadius(22),
            Background = new SolidColorBrush(Color.FromArgb(235, 22, 25, 34)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand),
            Opacity = 0,
            IsVisible = false,
            Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(240) } },
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 10,
                Children = { _nowDot, _nowLabel, _nowTitle, _nowClock },
            },
        };
        ToolTip.SetTip(_nowPlaying, "Click to hide");
        _nowPlaying.PointerPressed += (_, e) => { e.Handled = true; HideNowPlaying(); };
        return _nowPlaying;
    }

    /// <summary>
    /// A game Cogas cannot watch never reports an end, so its pill stays until
    /// clicked or the next launch — which is the honest thing to show.
    /// </summary>
    void StartNowPlaying(GameItemViewModel game)
    {
        ++_playingToken;
        _playingTitle = game.Title;
        _playingSince = DateTime.UtcNow;
        _playingEnded = false;
        _nowLabel.Text = "NOW PLAYING";
        _nowDot.Fill = Live;
        _nowTitle.Text = game.Title;
        TickNowPlaying();
        _nowPlaying.IsVisible = true;
        _nowPlaying.Opacity = 1;
    }

    void TickNowPlaying()
    {
        if (_playingTitle == null || _playingEnded) return;
        var elapsed = DateTime.UtcNow - _playingSince;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        _nowClock.Text = elapsed.TotalHours >= 1
            ? elapsed.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : elapsed.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }

    void HideNowPlaying()
    {
        _playingTitle = null;
        _nowPlaying.Opacity = 0;
        int token = _playingToken;
        DispatcherTimer.RunOnce(() => { if (token == _playingToken && _playingTitle == null) _nowPlaying.IsVisible = false; },
            TimeSpan.FromMilliseconds(260));
    }

    void HookSessions()
    {
        var sessions = _services.Sessions;
        Action<string, string?, DateTime> started = (title, _, since) =>
            Dispatcher.UIThread.Post(() => OnSessionStarted(title, since));
        Action<string, string?, int> ended = (title, _, minutes) =>
            Dispatcher.UIThread.Post(() => OnSessionEnded(title, minutes));
        sessions.SessionStarted += started;
        sessions.SessionEnded += ended;
        Closed += (_, _) =>
        {
            sessions.SessionStarted -= started;
            sessions.SessionEnded -= ended;
        };
    }

    bool IsPlaying(string title) =>
        _playingTitle != null &&
        TitleNormalizer.Normalize(title) == TitleNormalizer.Normalize(_playingTitle);

    /// <summary>The clock restarts from when the game itself appeared, not from the click.</summary>
    void OnSessionStarted(string title, DateTime since)
    {
        if (!IsPlaying(title) || _playingEnded) return;
        _playingSince = since;
        TickNowPlaying();
    }

    void OnSessionEnded(string title, int minutes)
    {
        if (!IsPlaying(title)) return;
        if (minutes < 0)
        {
            // Never seen running: say nothing rather than guess.
            HideNowPlaying();
            return;
        }
        _playingEnded = true;
        _nowDot.Fill = Done;
        _nowLabel.Text = "PLAYED";
        _nowClock.Text = minutes < 1 ? "under a minute" : Playtime.Text(minutes);
        int token = _playingToken;
        Later(8000, () => { if (token == _playingToken) HideNowPlaying(); });
    }
}
