using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Cogas.Views;

/// <summary>How Big Picture lays its home screen out.</summary>
public enum BigPictureLayout
{
    /// <summary>A row of tiles under the focused game's art (the PS5 home).</summary>
    Tiles,
    /// <summary>Shelves as blades, games as a list (the Xbox 360's 2005 dashboard).</summary>
    Blades,
    /// <summary>Shelves across, games down, crossing (the PlayStation 3's XMB).</summary>
    CrossBar,
}

/// <summary>
/// The looks Big Picture can wear, chosen in Settings.
/// <list type="bullet">
/// <item><b>PlayStation</b> — the PS5 home screen, as the Hisashi widget draws it:
///   logo and Play top left over the game's art, the row of games along the
///   bottom, white for focus, tiles that grow and glow.</item>
/// <item><b>Xbox 360</b> — the launch dashboard, "the Blades": each shelf a glossy
///   green blade, Left / Right sliding between them, the games a list with a
///   white bar on the chosen one, the game's art and Play in a pane beside it
///   (see <see cref="BladesHome"/>).</item>
/// <item><b>PlayStation 3</b> — the XrossMediaBar: shelves as a bar of icons
///   across, games as a column crossing it, over the month's colour and the
///   drifting wave (see <see cref="XmbHome"/>).</item>
/// </list>
/// Each also speaks its own controller's language in the hints: ✕ ○ △ □ or
/// Ⓐ Ⓑ Ⓧ Ⓨ, in their console's colours.
/// </summary>
public sealed class BigPictureStyle
{
    public const string PlayStationKey = "playstation";
    /// <summary>Kept as "xbox" so a choice saved before the 360 look replaced the Series one still reads as Xbox.</summary>
    public const string Xbox360Key = "xbox";
    public const string PlayStation3Key = "ps3";

    public required string Key { get; init; }
    public required string Name { get; init; }
    public required BigPictureLayout Layout { get; init; }

    /// <summary>The stage behind the art.</summary>
    public required Color Ink { get; init; }

    /// <summary>The Play button, the chosen tab, the chosen button in the details panel.</summary>
    public required IBrush Accent { get; init; }

    /// <summary>Text and glyphs drawn on <see cref="Accent"/>.</summary>
    public required IBrush OnAccent { get; init; }

    public required double TileCorner { get; init; }
    public required double TileFocusScale { get; init; }
    public required bool TileGlow { get; init; }
    public required double TabCorner { get; init; }
    public required double ButtonCorner { get; init; }

    /// <summary>The typeface, or null for the app's own.</summary>
    public FontFamily? Font { get; init; }

    /// <summary>The face buttons as this console prints them: accept, back, details, sort, then the shoulders.</summary>
    public required (string Glyph, Color Color) Accept { get; init; }
    public required (string Glyph, Color Color) Back { get; init; }
    public required (string Glyph, Color Color) Details { get; init; }
    public required (string Glyph, Color Color) Sort { get; init; }
    public required string Shoulders { get; init; }

    public static readonly BigPictureStyle PlayStation = new()
    {
        Key = PlayStationKey,
        Name = "PlayStation",
        Layout = BigPictureLayout.Tiles,
        Ink = Color.Parse("#0B0D12"),
        Accent = Brushes.White,
        OnAccent = new SolidColorBrush(Color.Parse("#0B0D12")),
        TileCorner = 14,
        TileFocusScale = 1.2,
        TileGlow = true,
        TabCorner = 16,
        ButtonCorner = 27,
        Accept = ("✕", Color.Parse("#7FA6E6")),
        Back = ("○", Color.Parse("#F26D6D")),
        Details = ("△", Color.Parse("#3FC8A8")),
        Sort = ("□", Color.Parse("#E59AD6")),
        Shoulders = "L1 / R1",
    };

    public static readonly BigPictureStyle Xbox360 = new()
    {
        Key = Xbox360Key,
        Name = "Xbox 360",
        Layout = BigPictureLayout.Blades,
        Ink = Color.Parse("#050705"),
        // White buttons with green lettering, as the dashboard's own.
        Accent = Brushes.White,
        OnAccent = new SolidColorBrush(Color.Parse("#1E5A0C")),
        TileCorner = 6,
        TileFocusScale = 1.08,
        TileGlow = false,
        TabCorner = 6,
        ButtonCorner = 8,
        Font = new FontFamily("Segoe UI, avares://Avalonia.Fonts.Inter/Assets#Inter"),
        Accept = ("Ⓐ", Color.Parse("#7ED321")),
        Back = ("Ⓑ", Color.Parse("#F25022")),
        Details = ("Ⓨ", Color.Parse("#FFB900")),
        Sort = ("Ⓧ", Color.Parse("#2F9BF0")),
        Shoulders = "LB / RB",
    };

    public static readonly BigPictureStyle PlayStation3 = new()
    {
        Key = PlayStation3Key,
        Name = "PlayStation 3",
        Layout = BigPictureLayout.CrossBar,
        Ink = Color.Parse("#000000"),
        Accent = Brushes.White,
        OnAccent = new SolidColorBrush(Color.Parse("#101010")),
        TileCorner = 4,
        TileFocusScale = 1.1,
        TileGlow = true,
        TabCorner = 4,
        ButtonCorner = 6,
        Font = new FontFamily("Segoe UI, avares://Avalonia.Fonts.Inter/Assets#Inter"),
        Accept = ("✕", Color.Parse("#7FA6E6")),
        Back = ("○", Color.Parse("#F26D6D")),
        Details = ("△", Color.Parse("#3FC8A8")),
        Sort = ("□", Color.Parse("#E59AD6")),
        Shoulders = "L1 / R1",
    };

    public static IReadOnlyList<BigPictureStyle> All { get; } = new[] { PlayStation, Xbox360, PlayStation3 };

    /// <summary>The style saved under <paramref name="key"/>; PlayStation, the original, for anything else.</summary>
    public static BigPictureStyle Find(string? key) =>
        All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) ?? PlayStation;

    /// <summary>
    /// The controller hint: each button's glyph in its own colour, then what it does.
    /// "Play" or "Install" depending on the focused game.
    /// </summary>
    public IEnumerable<Inline> PadHint(string accept, IBrush text)
    {
        var parts = new (string Glyph, Color Color, string What)[]
        {
            (Accept.Glyph, Accept.Color, accept),
            (Details.Glyph, Details.Color, "Details"),
            (Shoulders, Colors.White, Layout switch
            {
                BigPictureLayout.Blades => "Blades",
                BigPictureLayout.CrossBar => "Categories",
                _ => "Shelves",
            }),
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
