using Cogas.Models;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class XInputPadTests
{
    /// <summary>
    /// Big Picture polls with a stopwatch's elapsed time, which starts near zero.
    /// The first poll must look for pads rather than fall over working out how
    /// long it has been since the last look.
    /// </summary>
    [Fact]
    public void FirstPoll_AtTheStartOfTheClock_DoesNotThrow()
    {
        var pad = new XInputPad();
        var ex = Record.Exception(() => pad.TryRead(TimeSpan.Zero, out _, out _, out _));
        Assert.Null(ex);
        ex = Record.Exception(() => pad.TryRead(TimeSpan.FromMilliseconds(16), out _, out _, out _));
        Assert.Null(ex);
    }

    [Fact]
    public void FirstPoll_ProbesEverySlot()
    {
        // Whatever is plugged in, the first poll has to have asked: a connected
        // pad must show up straight away, not a second later or never.
        var pad = new XInputPad();
        pad.TryRead(TimeSpan.FromMilliseconds(5), out _, out _, out _);
        var probe = PadProbe.ConnectedSlots();
        Assert.Equal(probe > 0, pad.AnyConnected);
    }
}

/// <summary>Asks XInput directly how many pads are connected, to check XInputPad against.</summary>
static class PadProbe
{
    [System.Runtime.InteropServices.DllImport("xinput1_4.dll")]
    static extern int XInputGetState(int i, byte[] state);

    public static int ConnectedSlots()
    {
        int n = 0;
        var buffer = new byte[16];
        for (int i = 0; i < 4; i++) if (XInputGetState(i, buffer) == 0) n++;
        return n;
    }
}
