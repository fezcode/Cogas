using System.Runtime.InteropServices;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Reads Xbox-style controllers through XInput, the API every Windows game pad
/// speaks (Xbox pads natively; PlayStation and others through Steam Input or
/// DS4Windows). All connected pads are merged, so whichever one is in hand works.
///
/// Asking XInput about an empty slot is slow enough to matter at sixty polls a
/// second, so slots found empty are only looked at again once a second.
/// </summary>
public sealed class XInputPad
{
    const int Slots = 4;
    static readonly TimeSpan Reprobe = TimeSpan.FromSeconds(1);

    readonly bool[] _connected = new bool[Slots];
    // Null until the first poll, which always probes. (It was TimeSpan.MinValue,
    // and "now - MinValue" overflows: every poll threw, and no pad was ever read.)
    TimeSpan? _lastProbe;
    bool _unavailable;

    /// <summary>Whether any pad answered the last poll.</summary>
    public bool AnyConnected => _connected.Any(c => c);

    /// <summary>The merged state of every connected pad. False when none is connected or XInput is missing.</summary>
    public bool TryRead(TimeSpan now, out PadButton buttons, out short stickX, out short stickY)
    {
        buttons = PadButton.None;
        stickX = stickY = 0;
        if (_unavailable) return false;

        bool probe = _lastProbe is not { } last || now - last >= Reprobe;
        if (probe) _lastProbe = now;
        bool any = false;
        try
        {
            for (int i = 0; i < Slots; i++)
            {
                if (!_connected[i] && !probe) continue;
                var result = XInputGetState(i, out var state);
                _connected[i] = result == 0;
                if (result != 0) continue;
                any = true;
                buttons |= (PadButton)state.Gamepad.wButtons;
                // The stick leaned furthest wins; two pads' sticks do not add up.
                if (Math.Abs((int)state.Gamepad.sThumbLX) > Math.Abs((int)stickX)) stickX = state.Gamepad.sThumbLX;
                if (Math.Abs((int)state.Gamepad.sThumbLY) > Math.Abs((int)stickY)) stickY = state.Gamepad.sThumbLY;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // XInput ships with every Windows since 8; without it there are simply no pads.
            _unavailable = true;
            return false;
        }
        return any;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct XInputGamepad
    {
        public ushort wButtons;
        public byte bLeftTrigger, bRightTrigger;
        public short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct XInputState
    {
        public uint dwPacketNumber;
        public XInputGamepad Gamepad;
    }

    [DllImport("xinput1_4.dll")]
    static extern int XInputGetState(int userIndex, out XInputState state);
}
