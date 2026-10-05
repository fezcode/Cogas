namespace Cogas.Models;

/// <summary>An RGB colour, kept free of any UI library so the palette can be tested anywhere.</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    public Rgb Scale(double f) => new(
        (byte)Math.Clamp(R * f, 0, 255), (byte)Math.Clamp(G * f, 0, 255), (byte)Math.Clamp(B * f, 0, 255));
}

/// <summary>
/// The PlayStation 3's "Original" XMB background: its colour follows the month
/// and its brightness the time of day — bright at noon, deep at night. The
/// twelve colours are the console's own, approximately; the brightness curve is a
/// smooth version of its stepped one, so an evening fades rather than jumps.
/// </summary>
public static class XmbPalette
{
    /// <summary>The month's colour at full daylight, January first.</summary>
    static readonly Rgb[] Months =
    {
        new(0xB8, 0xBC, 0xC4),  // January: silver
        new(0xD8, 0xB0, 0x2A),  // February: gold
        new(0x6E, 0xB0, 0x3A),  // March: green
        new(0xE2, 0x86, 0xB0),  // April: pink
        new(0x3C, 0x9A, 0x4C),  // May: deep green
        new(0x9A, 0x6A, 0xC8),  // June: purple
        new(0x1F, 0xA8, 0xA0),  // July: teal
        new(0x4A, 0x9C, 0xE0),  // August: sky blue
        new(0x2E, 0x5C, 0xC8),  // September: blue
        new(0x8A, 0x3C, 0xA8),  // October: violet
        new(0x9C, 0x6A, 0x3A),  // November: brown
        new(0xC8, 0x2E, 0x2E),  // December: red
    };

    public static Rgb MonthColour(int month) => Months[Math.Clamp(month, 1, 12) - 1];

    /// <summary>
    /// How bright the background is at this time of day, 0.35 at night to 1 at
    /// noon: a cosine over the day, so it rises through the morning and falls
    /// through the evening.
    /// </summary>
    public static double Daylight(TimeSpan timeOfDay)
    {
        double hours = timeOfDay.TotalHours;
        double sun = (1 - Math.Cos((hours / 24) * 2 * Math.PI)) / 2;   // 0 at midnight, 1 at noon
        return 0.35 + 0.65 * sun;
    }

    /// <summary>The top and bottom of the background gradient for this moment.</summary>
    public static (Rgb Top, Rgb Bottom) For(DateTime local)
    {
        var colour = MonthColour(local.Month);
        var light = Daylight(local.TimeOfDay);
        return (colour.Scale(light), colour.Scale(light * 0.42));
    }
}
