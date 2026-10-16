using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Cogas.Views;

/// <summary>
/// How Big Picture names a controller's buttons in its hints, chosen in Settings
/// apart from the look: an Xbox pad is the same pad whether Big Picture is
/// dressed as a PS5 or an Xbox 360. Xbox is the default, since every controller
/// Cogas reads arrives through XInput with the Xbox layout — a PlayStation pad
/// included, when Steam Input or DS4Windows passes it on. The PlayStation
/// scheme is for those who would rather see the symbols printed on their pad.
/// </summary>
public sealed class ControllerScheme
{
    public const string XboxKey = "xbox";
    public const string PlayStationKey = "playstation";

    public required string Key { get; init; }
    public required string Name { get; init; }

    /// <summary>The face buttons as this pad prints them, in their colours, and the shoulder pair.</summary>
    public required (string Glyph, Color Color) Accept { get; init; }
    public required (string Glyph, Color Color) Back { get; init; }
    public required (string Glyph, Color Color) Details { get; init; }
    public required (string Glyph, Color Color) Sort { get; init; }
    public required string Shoulders { get; init; }

    public static readonly ControllerScheme Xbox = new()
    {
        Key = XboxKey,
        Name = "Xbox",
        Accept = ("Ⓐ", Color.Parse("#7ED321")),
        Back = ("Ⓑ", Color.Parse("#F25022")),
        Details = ("Ⓨ", Color.Parse("#FFB900")),
        Sort = ("Ⓧ", Color.Parse("#2F9BF0")),
        Shoulders = "LB / RB",
    };

    public static readonly ControllerScheme PlayStation = new()
    {
        Key = PlayStationKey,
        Name = "PlayStation",
        Accept = ("✕", Color.Parse("#7FA6E6")),
        Back = ("○", Color.Parse("#F26D6D")),
        Details = ("△", Color.Parse("#3FC8A8")),
        Sort = ("□", Color.Parse("#E59AD6")),
        Shoulders = "L1 / R1",
    };

    public static IReadOnlyList<ControllerScheme> All { get; } = new[] { Xbox, PlayStation };

    /// <summary>The scheme saved under <paramref name="key"/>; Xbox for anything else.</summary>
    public static ControllerScheme Find(string? key) =>
        All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) ?? Xbox;

    /// <summary>
    /// The controller hint: each button's glyph in its own colour, then what it
    /// does. <paramref name="accept"/> is "Play" or "Install" for the focused
    /// game; <paramref name="shelves"/> is what the look calls its shelves.
    /// </summary>
    public IEnumerable<Inline> Hint(string accept, string shelves, IBrush text)
    {
        var parts = new (string Glyph, Color Color, string What)[]
        {
            (Accept.Glyph, Accept.Color, accept),
            (Details.Glyph, Details.Color, "Details"),
            (Shoulders, Colors.White, shelves),
            (Sort.Glyph, Sort.Color, "Sort"),
            (Back.Glyph, Back.Color, "Back"),
        };
        for (int i = 0; i < parts.Length; i++)
        {
            var (glyph, color, what) = parts[i];
            if (i > 0) yield return new Run("    ·    ") { Foreground = text };
            yield return new Run(glyph) { Foreground = new SolidColorBrush(color), FontWeight = FontWeight.Bold };
            yield return new Run("  " + what) { Foreground = text };
        }
    }
}
