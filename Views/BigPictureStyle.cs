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
/// The controller's buttons are named by a <see cref="ControllerScheme"/>,
/// chosen separately: the pad in hand does not change with the look.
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

    /// <summary>What the look calls its shelves in the controller hint.</summary>
    public string ShelvesWord => Layout switch
    {
        BigPictureLayout.Blades => "Blades",
        BigPictureLayout.CrossBar => "Categories",
        _ => "Shelves",
    };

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
    };

    public static IReadOnlyList<BigPictureStyle> All { get; } = new[] { PlayStation, Xbox360, PlayStation3 };

    /// <summary>The style saved under <paramref name="key"/>; PlayStation, the original, for anything else.</summary>
    public static BigPictureStyle Find(string? key) =>
        All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase)) ?? PlayStation;
}
