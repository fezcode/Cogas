namespace Cogas.Models;

/// <summary>An XInput gamepad's buttons, as the <c>wButtons</c> field reports them.</summary>
[Flags]
public enum PadButton : ushort
{
    None = 0,
    DPadUp = 0x0001,
    DPadDown = 0x0002,
    DPadLeft = 0x0004,
    DPadRight = 0x0008,
    Start = 0x0010,
    Back = 0x0020,
    LeftShoulder = 0x0100,
    RightShoulder = 0x0200,
    A = 0x1000,
    B = 0x2000,
    X = 0x4000,
    Y = 0x8000,
}

/// <summary>What a press on the pad means to Big Picture.</summary>
public enum PadAction { Left, Right, Up, Down, Accept, Back, Details, Sort, PrevShelf, NextShelf }

/// <summary>
/// Turns polled gamepad state into navigation, the way a console's shell does:
/// a button acts once when it goes down, and a held direction (D-pad or left
/// stick) acts at once, then after a pause repeats, and speeds up the longer it
/// is held. Pure — the caller supplies the time — so it can be tested without a pad.
/// </summary>
public sealed class PadNavigator
{
    /// <summary>How far the stick must lean to count; about half its travel, so a resting stick never drifts the focus.</summary>
    public const short Deadzone = 16000;

    public static readonly TimeSpan FirstRepeat = TimeSpan.FromMilliseconds(380);
    public static readonly TimeSpan Repeat = TimeSpan.FromMilliseconds(120);
    public static readonly TimeSpan FastRepeat = TimeSpan.FromMilliseconds(55);
    /// <summary>Held this long, a direction repeats at <see cref="FastRepeat"/>.</summary>
    public static readonly TimeSpan SpeedUpAfter = TimeSpan.FromMilliseconds(1500);

    static readonly (PadButton Button, PadAction Action)[] Presses =
    {
        (PadButton.A, PadAction.Accept),
        (PadButton.B, PadAction.Back),
        (PadButton.Y, PadAction.Details),
        // The ☰ Menu button: a console's "options" for the focused game.
        (PadButton.Start, PadAction.Details),
        (PadButton.X, PadAction.Sort),
        (PadButton.LeftShoulder, PadAction.PrevShelf),
        (PadButton.RightShoulder, PadAction.NextShelf),
    };

    PadButton _previous;
    PadAction? _held;
    TimeSpan _heldSince, _next;

    /// <summary>
    /// Feeds one poll. <paramref name="stickX"/> / <paramref name="stickY"/> are the
    /// left stick, Y positive upwards as XInput reports it. Returns what to do, in order.
    /// </summary>
    public List<PadAction> Update(PadButton buttons, short stickX, short stickY, TimeSpan now)
    {
        var actions = new List<PadAction>();

        var pressed = buttons & ~_previous;
        _previous = buttons;
        foreach (var (button, action) in Presses)
            if (pressed.HasFlag(button)) actions.Add(action);

        var direction = Direction(buttons, stickX, stickY);
        if (direction != _held)
        {
            _held = direction;
            _heldSince = now;
            _next = now + FirstRepeat;
            if (direction is { } d) actions.Add(d);
        }
        else if (direction is { } d && now >= _next)
        {
            actions.Add(d);
            _next = now + (now - _heldSince >= SpeedUpAfter ? FastRepeat : Repeat);
        }
        return actions;
    }

    /// <summary>Forget what is held, e.g. when the window loses focus, so nothing repeats on return.</summary>
    public void Reset()
    {
        _previous = PadButton.None;
        _held = null;
    }

    /// <summary>The D-pad wins over the stick; on the stick the axis leaned on harder wins.</summary>
    static PadAction? Direction(PadButton buttons, short x, short y)
    {
        if (buttons.HasFlag(PadButton.DPadLeft)) return PadAction.Left;
        if (buttons.HasFlag(PadButton.DPadRight)) return PadAction.Right;
        if (buttons.HasFlag(PadButton.DPadUp)) return PadAction.Up;
        if (buttons.HasFlag(PadButton.DPadDown)) return PadAction.Down;

        int ax = Math.Abs((int)x), ay = Math.Abs((int)y);
        if (Math.Max(ax, ay) < Deadzone) return null;
        if (ax >= ay) return x < 0 ? PadAction.Left : PadAction.Right;
        return y > 0 ? PadAction.Up : PadAction.Down;
    }
}
