using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Cogas.Models;
using Cogas.Services;
using Cogas.ViewModels;

namespace Cogas.Views;

/// <summary>
/// Big Picture's input. Keyboard, controller and mouse all come down to the same
/// few moves, so each works everywhere the others do:
/// <list type="bullet">
/// <item>Left / Right (D-pad, stick): browse. Home / End, Page Up / Down jump.</item>
/// <item>Enter / Space (A): play, or install an owned game.</item>
/// <item>Up (Y): the game's details. Down or Esc (B) closes them.</item>
/// <item>Tab / Shift+Tab (RB / LB): the next or previous tab. Backspace: back to All.</item>
/// <item>Ctrl+S (X): change the sort.</item>
/// <item>Typing letters searches; Backspace edits, Esc clears.</item>
/// <item>Esc (B) with nothing open leaves Big Picture; F11 always does.</item>
/// </list>
/// </summary>
internal sealed partial class BigPictureWindow
{
    enum Nav { Left, Right, Up, Down, Home, End, PageLeft, PageRight, Accept, Back, Details, Sort, PrevShelf, NextShelf }

    readonly XInputPad _pad = new();
    readonly PadNavigator _padNav = new();
    readonly Stopwatch _padClock = Stopwatch.StartNew();
    DispatcherTimer? _padTimer;
    bool _padSeen;

    string _query = "";
    double _wheel;
    TimeSpan _lastWheelStep;
    BigPictureDetails? _details;

    // The pointer only takes focus once it has really moved. A row that scrolls
    // under a still pointer (the keyboard moved it) makes tiles report the
    // pointer entering them, and following that would yank the focus back.
    Point? _lastPointer;
    bool _pointerArmed;

    void HookInput()
    {
        // Tunnelling, so Tab reaches us before keyboard navigation spends it.
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnTextInput, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnAnyPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);

        // Sixty polls a second while Big Picture is in front; none while a game is.
        _padTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Input, (_, _) => PollPad());
        Opened += (_, _) => _padTimer.Start();
        Closed += (_, _) => _padTimer.Stop();
        Deactivated += (_, _) => _padNav.Reset();
        UpdateHint();
    }

    // ---- keyboard ----

    void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11) { e.Handled = true; Dismiss(); return; }

        Nav? nav = e.Key switch
        {
            Key.Escape => Nav.Back,
            Key.Left => Nav.Left,
            Key.Right => Nav.Right,
            Key.Up => Nav.Up,
            Key.Down => Nav.Down,
            Key.Home => Nav.Home,
            Key.End => Nav.End,
            Key.PageUp => Nav.PageLeft,
            Key.PageDown => Nav.PageRight,
            Key.Enter => Nav.Accept,
            // While typing, a space is part of the search, not Play.
            Key.Space when _query.Length == 0 => Nav.Accept,
            Key.Tab => e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? Nav.PrevShelf : Nav.NextShelf,
            Key.S when e.KeyModifiers.HasFlag(KeyModifiers.Control) => Nav.Sort,
            Key.I when e.KeyModifiers.HasFlag(KeyModifiers.Control) => Nav.Details,
            _ => null,
        };
        if (nav is { } n)
        {
            e.Handled = true;
            _pointerArmed = false;
            Handle(n);
            return;
        }

        if (e.Key == Key.Back)
        {
            e.Handled = true;
            if (_details != null || !_ready) return;
            if (_query.Length > 0) Search(_query[..^1]);
            else if (_shelfIndex != 0) SetShelf(0, Focused, rise: true);
        }
    }

    /// <summary>Letters, digits and punctuation start or extend a search.</summary>
    void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (_details != null || !_ready || string.IsNullOrEmpty(e.Text)) return;
        if (_content.Playable.Count + _content.NotInstalled.Count == 0) return;
        var typed = new string(e.Text.Where(c => !char.IsControl(c)).ToArray());
        // A space only means something once there is a word to follow.
        if (typed.Length == 0 || (_query.Length == 0 && string.IsNullOrWhiteSpace(typed))) return;
        e.Handled = true;
        Search(_query + typed);
    }

    // ---- controller ----

    void PollPad()
    {
        var now = _padClock.Elapsed;
        bool connected = _pad.TryRead(now, out var buttons, out var x, out var y);
        if (connected != _padSeen)
        {
            _padSeen = connected;
            UpdateHint();
        }
        // Only the window in front listens: a pad in a game must not drive this.
        if (!connected || !IsActive || _dismissing) return;
        foreach (var action in _padNav.Update(buttons, x, y, now))
        {
            _pointerArmed = false;
            Handle(action switch
            {
                PadAction.Left => Nav.Left,
                PadAction.Right => Nav.Right,
                PadAction.Up => Nav.Up,
                PadAction.Down => Nav.Down,
                PadAction.Accept => Nav.Accept,
                PadAction.Back => Nav.Back,
                PadAction.Details => Nav.Details,
                PadAction.Sort => Nav.Sort,
                PadAction.PrevShelf => Nav.PrevShelf,
                _ => Nav.NextShelf,
            });
        }
    }

    /// <summary>The hint beside Play speaks whichever language is in hand.</summary>
    void UpdateHint()
    {
        bool install = Focused is { Installed: false };
        var inlines = _hint.Inlines ??= new Avalonia.Controls.Documents.InlineCollection();
        inlines.Clear();
        if (_padSeen)
            inlines.AddRange(_scheme.Hint(install ? "Install" : "Play", _style.ShelvesWord, Faint));
        else
            inlines.Add(new Avalonia.Controls.Documents.Run(_listHome != null
                ? $"Enter to {(install ? "install" : "play")}  ·  Up/Down to browse  ·  Left/Right for {(_style.Layout == BigPictureLayout.Blades ? "blades" : "categories")}  ·  Ctrl+I for details  ·  type to search  ·  Esc to close"
                : $"Enter to {(install ? "install" : "play")}  ·  Up for details  ·  Tab for shelves  ·  type to search  ·  Esc to close"));
    }

    // ---- one set of moves ----

    void Handle(Nav nav)
    {
        if (_dismissing) return;
        if (_details != null)
        {
            switch (nav)
            {
                case Nav.Left: _details.Move(-1); break;
                case Nav.Right: _details.Move(1); break;
                case Nav.Accept: _details.Activate(); break;
                case Nav.Back or Nav.Down or Nav.Details: CloseDetails(); break;
            }
            return;
        }

        if (nav == Nav.Back)
        {
            if (_query.Length > 0) SetShelf(_shelfIndex, Focused, rise: true);
            else Dismiss();
            return;
        }
        if (!_ready || _busy) return;

        // The blades turn the axes round: the list runs up and down, the blades
        // (shelves) left and right, and details are Y or Ctrl+I only.
        if (_listHome != null)
            nav = nav switch
            {
                Nav.Up => Nav.Left,
                Nav.Down => Nav.Right,
                Nav.Left => Nav.PrevShelf,
                Nav.Right => Nav.NextShelf,
                _ => nav,
            };
        else if (nav == Nav.Up)
            nav = Nav.Details;

        switch (nav)
        {
            case Nav.Accept: Play(_focus.Index); return;
            case Nav.Details: OpenDetails(); return;
            case Nav.Sort: CycleSort(); return;
            case Nav.PrevShelf: StepShelf(-1); return;
            case Nav.NextShelf: StepShelf(1); return;
        }

        if (_games.Count == 0) return;
        int page = _listHome?.VisibleRows ?? _layout.VisibleCount;
        bool moved = nav switch
        {
            Nav.Left => _focus.Move(-1),
            Nav.Right => _focus.Move(1),
            Nav.Home => _focus.Home(),
            Nav.End => _focus.End(),
            Nav.PageLeft => _focus.Move(-page),
            Nav.PageRight => _focus.Move(page),
            _ => false,
        };
        if (moved) Show(_focus.Index, follow: true);
    }

    void StepShelf(int step)
    {
        if (_shelves.Count < 2 && _query.Length == 0) return;
        // From a search, the tabs pick up where they were before it.
        var next = _query.Length > 0 ? _shelfIndex : (_shelfIndex + step + _shelves.Count) % _shelves.Count;
        SetShelf(next, Focused, rise: true);
    }

    // ---- pointer ----

    void OnAnyPointerMoved(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_lastPointer is { } q && Math.Abs(p.X - q.X) + Math.Abs(p.Y - q.Y) < 2) return;
        // The first report is wherever the pointer already was when the screen opened.
        _pointerArmed = _lastPointer != null;
        _lastPointer = p;
    }

    /// <summary>A click on a row picks it; a click on the row already picked plays it.</summary>
    void ClickRow(int index)
    {
        if (!_ready || _busy) return;
        if (_focus.Index == index) Play(index);
        else if (_focus.Select(index)) Show(index, follow: true);
    }

    void PointAt(int index)
    {
        // In the list homes the focus never follows the pointer: there the rows
        // move with the focus, and a still pointer would chase them down the list.
        if (_listHome != null) return;
        if (_details == null && _pointerArmed && _ready && !_busy && _focus.Select(index)) Show(index, follow: false);
    }

    void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        e.Handled = true;
        if (_details != null) return;
        if (_listHome != null)
        {
            // One game per notch. A touchpad reports a stream of tiny deltas; they
            // add up to a notch rather than each counting as one, and steps come no
            // faster than the list can be seen to move.
            if (!_ready || _busy) return;
            _wheel += e.Delta.Y;
            int move = _wheel >= 1 ? -1 : _wheel <= -1 ? 1 : 0;
            if (move == 0) return;
            _wheel = 0;
            var now = _padClock.Elapsed;
            if (now - _lastWheelStep < TimeSpan.FromMilliseconds(90)) return;
            _lastWheelStep = now;
            if (_focus.Move(move)) Show(_focus.Index, follow: true);
            return;
        }
        if (_tiles.Count == 0) return;
        var step = BigPictureTile.Size + TileGap;
        ScrollTo(_layout.Scroll(_offset, -(e.Delta.Y + e.Delta.X) * step, _tiles.Count));
    }

    // ---- search and sort ----

    /// <summary>
    /// Filters the row to titles matching <paramref name="query"/>, across every
    /// playable game and then the owned ones; an empty query goes back to the tab
    /// the search started from.
    /// </summary>
    void Search(string query)
    {
        if (query.Length == 0)
        {
            SetShelf(_shelfIndex, Focused, rise: false);
            return;
        }
        _query = query;
        var owned = _shelves.FirstOrDefault(s => s.Kind == ShelfKind.NotInstalled)?.Games
                    ?? (IReadOnlyList<GameItemViewModel>)Array.Empty<GameItemViewModel>();
        var results = BigPictureShelf.Search(_shelves[0].Games.Concat(owned), query);
        ShowShelf(new BigPictureShelf(query, ShelfKind.Search, results), keep: null, rise: false);
        // Tiles appear at once while typing; rising them per keystroke only flickers.
        foreach (var tile in _tiles)
        {
            tile.Opacity = 1;
            tile.RenderTransform = At(0, 0);
        }
    }

    /// <summary>Recent → A to Z → Most played, remembered for next time. Every tab is re-sorted in place.</summary>
    void CycleSort()
    {
        _sort = _sort.Next();
        _sortText.Text = _sort.Label();
        try { _services.Settings.Set(SortSetting, _sort.ToString()); }
        catch { /* an unsaved preference is not worth interrupting anyone over */ }
        ShowToast($"Sorted: {_sort.Label()}", error: false);

        // A new order is for seeing from the top: holding on to the focused game
        // dropped A to Z at "78 of 83", which reads as if nothing was sorted.
        var at = _current;
        _shelves = BuildShelves();
        RebuildTabs();
        if (_query.Length > 0)
        {
            Search(_query);
            return;
        }
        // The same tab as before, found again by what it is.
        var index = _shelves.FindIndex(s => s.Kind == at.Kind && s.Name == at.Name);
        SetShelf(index >= 0 ? index : 0, keep: null, rise: true);
    }

    // ---- details ----

    void OpenDetails()
    {
        if (_details != null || Focused is not { } game) return;
        var index = _focus.Index;

        var actions = new List<DetailAction>
        {
            game.Installed
                ? new DetailAction("Play", "IconPlay", () => { CloseDetails(); Play(index); })
                : new DetailAction("Install", "IconDownload", () => { CloseDetails(); Play(index); }),
        };
        if (game.HasInstallDir)
            actions.Add(new DetailAction("Open folder", "IconFolder", () => Services.Launcher.OpenFolder(game.InstallDirectory!)));
        if ((game.ClientStoreUri ?? game.WebStoreUri) is { } store)
            actions.Add(new DetailAction("Store page", "IconStore", () => Services.Launcher.OpenUrl(store)));
        actions.Add(new DetailAction("Back", "IconClose", CloseDetails));

        var details = new BigPictureDetails(game, actions, Inset, _style) { Opacity = 0 };
        // A click on the dimmed backdrop, not on the panel's content, closes it.
        details.PointerPressed += (_, e) =>
        {
            if (ReferenceEquals(e.Source, details)) { e.Handled = true; CloseDetails(); }
        };
        // Above the row and the info, below the toast and the now-playing pill.
        _stage.Children.Insert(_stage.Children.IndexOf(_nowPlaying), details);
        _details = details;
        ShowHome(false);
        Dispatcher.UIThread.Post(() =>
        {
            details.Transitions = new Transitions
            {
                new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) },
            };
            details.Opacity = 1;
        }, DispatcherPriority.Render);

        _ = LoadDetails(game);
    }

    /// <summary>
    /// The home screen's own text, buttons, tabs and row step aside while the
    /// details panel is up — through its dimmed ground they only read as ghosts.
    /// The backdrop art stays.
    /// </summary>
    void ShowHome(bool show)
    {
        if (_tabsHost != null) _tabsHost.IsVisible = show;
        if (_listHome != null) _listHome.IsVisible = show;
        _strip.IsVisible = show;
        _info.IsVisible = show && _games.Count > 0;
        _noResults.IsVisible = show && _games.Count == 0;
    }

    async Task LoadDetails(GameItemViewModel game)
    {
        try { await _library.LoadDetailsAsync(game); }
        catch { /* the panel shows what it already has */ }
    }

    void CloseDetails()
    {
        if (_details is not { } details) return;
        _details = null;
        details.IsHitTestVisible = false;
        details.Opacity = 0;
        ShowHome(true);
        DispatcherTimer.RunOnce(() => _stage.Children.Remove(details), TimeSpan.FromMilliseconds(200));
    }
}
