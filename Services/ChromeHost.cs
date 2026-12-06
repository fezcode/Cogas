using Avalonia.Controls;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Tells every window which chrome style is in force, as a style class on the
/// window (<c>chrome-classic</c> and so on). The shell's parts pick their
/// templates from that class, so changing style restyles open windows in place.
/// </summary>
public static class ChromeHost
{
    public static ChromeStyle Current { get; private set; } = ChromeStyle.Classic;

    /// <summary>Raised after the style changes; never for a no-op set.</summary>
    public static event Action? Changed;

    public static string ClassFor(ChromeStyle style) => "chrome-" + style.ToString().ToLowerInvariant();

    public static void Set(ChromeStyle style)
    {
        if (style == Current) return;
        Current = style;
        Changed?.Invoke();
    }

    /// <summary>Gives a window the current class and keeps it in step until it closes.</summary>
    public static void Attach(Window window)
    {
        void Sync()
        {
            foreach (var style in Enum.GetValues<ChromeStyle>())
                window.Classes.Set(ClassFor(style), style == Current);
        }

        Changed += Sync;
        window.Closed += (_, _) => Changed -= Sync;
        Sync();
    }
}
