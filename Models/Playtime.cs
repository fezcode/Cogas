using System.Globalization;

namespace Cogas.Models;

/// <summary>
/// Formats store-reported playtime for display.
///
/// Steam reports minutes. Showing raw minutes is unreadable past an afternoon, and
/// showing whole hours throws away the difference between "barely touched" and "a
/// weekend", so short sessions keep a decimal and long ones do not.
/// </summary>
public static class Playtime
{
    /// <summary>
    /// Human text for a minute count. Null input means the platform reported nothing at
    /// all, which is not the same as zero: an empty string says "we do not know",
    /// "Never played" says "we asked and the answer was none".
    /// </summary>
    public static string Text(int? minutes) => minutes switch
    {
        null => "",
        <= 0 => "Never played",
        < 60 => $"{minutes} min",
        < 600 => $"{(minutes.Value / 60.0).ToString("0.#", CultureInfo.InvariantCulture)} h",
        _ => $"{minutes.Value / 60} h",
    };

    /// <summary>Short form for a tile badge: no "Never played", just nothing.</summary>
    public static string Badge(int? minutes) => minutes is null or <= 0 ? "" : Text(minutes);
}
