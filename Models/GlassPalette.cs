using Avalonia.Media;

namespace Cogas.Models;

/// <summary>What the OS paints behind the window before the glass goes on top.</summary>
public enum BackdropMaterial
{
    /// <summary>Windows 11 Mica: the wallpaper, heavily blurred and tinted. Falls back to acrylic.</summary>
    Mica,
    /// <summary>Acrylic: whatever is behind the window, frosted.</summary>
    Acrylic,
    /// <summary>A plain blur of what is behind the window, lighter than acrylic.</summary>
    Blur,
    /// <summary>No see-through at all; the tint is painted opaque.</summary>
    Solid,
}

/// <summary>
/// The appearance choices of the Atelier Glass theme. Every slider is 0..1;
/// <see cref="GlassPalette"/> turns them into colours.
/// </summary>
public sealed class GlassAppearance
{
    public BackdropMaterial Material { get; set; } = BackdropMaterial.Mica;
    /// <summary>Frost and edge light on the glass: 0 is flat tinted panes, 1 is a strong sheen.</summary>
    public double Glassiness { get; set; } = 0.6;
    /// <summary>How much of the backdrop shows through: 0 is opaque, 1 is barely there.</summary>
    public double Transparency { get; set; } = 0.55;
    /// <summary>How strongly the tint colours the dark glass.</summary>
    public double ColorLevel { get; set; } = 0.5;
    public string Tint { get; set; } = GlassPalette.DefaultTint;

    public GlassAppearance Clone() => (GlassAppearance)MemberwiseClone();

    /// <summary>Clamps everything into range, so a hand-edited setting cannot break the theme.</summary>
    public GlassAppearance Normalised()
    {
        var a = Clone();
        a.Glassiness = Clamp01(a.Glassiness);
        a.Transparency = Clamp01(a.Transparency);
        a.ColorLevel = Clamp01(a.ColorLevel);
        if (!Enum.IsDefined(a.Material)) a.Material = BackdropMaterial.Mica;
        if (string.IsNullOrWhiteSpace(a.Tint) || !Color.TryParse(a.Tint, out _)) a.Tint = GlassPalette.DefaultTint;
        return a;
    }

    /// <summary>Reads the appearance from settings; anything missing or malformed takes its default.</summary>
    public static GlassAppearance Load(Func<string, string?> get)
    {
        var a = new GlassAppearance();
        if (Enum.TryParse<BackdropMaterial>(get("glass_material"), true, out var m)) a.Material = m;
        if (get("glass_tint") is { } tint) a.Tint = tint;
        a.Glassiness = Number(get("glass_glassiness"), a.Glassiness);
        a.Transparency = Number(get("glass_transparency"), a.Transparency);
        a.ColorLevel = Number(get("glass_color_level"), a.ColorLevel);
        return a.Normalised();
    }

    public void Save(Action<string, string?> set)
    {
        var a = Normalised();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        set("glass_material", a.Material.ToString());
        set("glass_tint", a.Tint);
        set("glass_glassiness", a.Glassiness.ToString("0.###", inv));
        set("glass_transparency", a.Transparency.ToString("0.###", inv));
        set("glass_color_level", a.ColorLevel.ToString("0.###", inv));
    }

    /// <summary>Whether two appearances would draw the same glass.</summary>
    public bool Same(GlassAppearance other) =>
        Material == other.Material && TintColor == other.TintColor &&
        Math.Abs(Glassiness - other.Glassiness) < 0.0005 &&
        Math.Abs(Transparency - other.Transparency) < 0.0005 &&
        Math.Abs(ColorLevel - other.ColorLevel) < 0.0005;

    static double Number(string? text, double fallback) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;

    public Color TintColor => Color.TryParse(Tint, out var c) ? c : Color.Parse(GlassPalette.DefaultTint);

    static double Clamp01(double v) => double.IsFinite(v) ? Math.Clamp(v, 0, 1) : 0.5;
}

/// <summary>
/// Atelier's colour maths, carried over as they are: dark iridescent glass tinted
/// violet, with sky and peach in the sheen. Free of <c>Application</c> so the
/// numbers can be tested; <see cref="Cogas.Services.GlassTheme"/> writes them.
/// </summary>
public static class GlassPalette
{
    public const string DefaultTint = "#8B6CF0";

    /// <summary>Tints lifted from Atelier's icon, plus a neutral for people who want no colour.</summary>
    public static readonly IReadOnlyList<(string Name, Color Color)> Presets = new[]
    {
        ("Amethyst", Color.Parse("#8B6CF0")),
        ("Lavender", Color.Parse("#B7A4F5")),
        ("Iris",     Color.Parse("#6F7DF7")),
        ("Sky",      Color.Parse("#6CC3F2")),
        ("Rose",     Color.Parse("#EC8DCB")),
        ("Peach",    Color.Parse("#FFA97E")),
        ("Graphite", Color.Parse("#8E93A3")),
    };

    public static readonly Color Ink = Color.Parse("#0C0A12");
    public static readonly Color Sky = Color.Parse("#8FD3FF");
    public static readonly Color Peach = Color.Parse("#FFB38A");
    public static readonly Color Pink = Color.Parse("#F4A6D7");

    public static Color Mix(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        byte L(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
        return Color.FromArgb(L(a.A, b.A), L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
    }

    public static Color Alpha(Color c, double a) =>
        Color.FromArgb((byte)Math.Round(Math.Clamp(a, 0, 1) * 255), c.R, c.G, c.B);

    public static Color White(double a) => Alpha(Avalonia.Media.Colors.White, a);

    /// <summary>The tinted near-black everything is built on.</summary>
    public static Color Base(GlassAppearance a) => Mix(Ink, a.TintColor, 0.04 + 0.26 * a.ColorLevel);

    /// <summary>The accent as text and icon colour: the tint, lifted enough to read on dark glass.</summary>
    public static Color AccentOf(GlassAppearance a) => Mix(a.TintColor, Avalonia.Media.Colors.White, 0.28);

    /// <summary>
    /// The tint with its hue turned. A grey tint has no hue to turn, so it is
    /// given some colour to work with, as Atelier's hue slider does.
    /// </summary>
    public static Color WithHue(Color tint, double hue)
    {
        var hsv = tint.ToHsv();
        double s = hsv.S < 0.2 ? 0.55 : hsv.S;
        double v = hsv.V < 0.5 ? 0.94 : hsv.V;
        return HsvColor.ToRgb(Math.Clamp(hue, 0, 360), s, v);
    }

    /// <summary>Every flat <c>Atelier.*</c> brush colour, by resource key.</summary>
    public static IReadOnlyDictionary<string, Color> Colors(GlassAppearance a)
    {
        double g = a.Glassiness, t = a.Transparency, c = a.ColorLevel;
        var tint = a.TintColor;
        var baseColor = Base(a);
        var white = Avalonia.Media.Colors.White;

        // How much of the OS backdrop is let through. Solid keeps the panes opaque,
        // whatever the slider says.
        double see = a.Material == BackdropMaterial.Solid ? 0 : t;

        return new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            // Never fully clear: past about 75% a bright wallpaper washes the text out.
            ["Atelier.BackdropBrush"] = Alpha(baseColor, 1 - 0.75 * see),
            // Dialogs are for reading and deciding, so they keep most of their body.
            ["Atelier.DialogBackdropBrush"] = Alpha(baseColor, 1 - 0.28 * see),
            ["Atelier.ChromeBrush"] = Alpha(Mix(baseColor, white, 0.03), 0.62 - 0.34 * see),
            ["Atelier.PaneBrush"] = Alpha(Mix(baseColor, white, 0.02), 0.55 - 0.28 * see),
            ["Atelier.CardBrush"] = White(0.04 + 0.05 * g),
            ["Atelier.CardHoverBrush"] = White(0.08 + 0.07 * g),
            ["Atelier.CardPressedBrush"] = White(0.03 + 0.03 * g),
            ["Atelier.StrokeBrush"] = White(0.06 + 0.07 * g),
            ["Atelier.StrokeStrongBrush"] = White(0.12 + 0.10 * g),
            ["Atelier.DividerBrush"] = White(0.05 + 0.04 * g),
            ["Atelier.PopupBrush"] = Alpha(Mix(Ink, tint, 0.08 + 0.18 * c), 0.97),
            ["Atelier.PopupStrokeBrush"] = White(0.10 + 0.06 * g),

            ["Atelier.TextBrush"] = Color.Parse("#F5F2FF"),
            ["Atelier.TextSecondaryBrush"] = Mix(Color.Parse("#D2CDE2"), tint, 0.12 * c),
            ["Atelier.TextMutedBrush"] = Mix(Color.Parse("#A6A0BA"), tint, 0.15 * c),
            ["Atelier.TextFaintBrush"] = Mix(Color.Parse("#807A94"), tint, 0.15 * c),

            ["Atelier.AccentBrush"] = AccentOf(a),
            // Primary buttons: the tint as one flat fill, deep enough for white text.
            ["Atelier.AccentSolidBrush"] = Mix(tint, Ink, 0.22),
            ["Atelier.AccentSolidHoverBrush"] = Mix(tint, Ink, 0.08),
            ["Atelier.AccentSolidPressedBrush"] = Mix(tint, Ink, 0.34),
            ["Atelier.AccentSoftBrush"] = Alpha(tint, 0.18 + 0.14 * c),
            ["Atelier.AccentStrokeBrush"] = Alpha(Mix(tint, white, 0.18), 0.85),
            ["Atelier.DangerBrush"] = Color.Parse("#FF8FA3"),
            ["Atelier.DangerSoftBrush"] = Color.Parse("#33FF6F8A"),
            ["Atelier.SuccessBrush"] = Color.Parse("#86E3B5"),
            ["Atelier.WarmBrush"] = Mix(Peach, tint, 0.1),
        };
    }

    /// <summary>
    /// The glass expressed as a Cogas theme, so every existing view follows it
    /// through the tokens it already reads.
    /// </summary>
    public static ThemeDefinition Definition(GlassAppearance appearance)
    {
        var c = Colors(appearance.Normalised());
        string H(string key) => c["Atelier." + key].ToString();

        return new ThemeDefinition(
            Key: "atelier-glass",
            Name: "Atelier Glass",
            Description: "Dark iridescent glass over the desktop, from Atelier",
            PaletteLabel: "SIGNATURE",
            // Pages sit directly on the glass.
            Bg0: "#00000000",
            BgSidebar: H("PaneBrush"),
            BgTopBar: H("ChromeBrush"),
            BgElevated: H("PopupBrush"),
            Surface: H("CardBrush"),
            SurfaceHover: H("CardHoverBrush"),
            SurfaceActive: H("CardPressedBrush"),
            Line: H("StrokeBrush"),
            LineBright: H("StrokeStrongBrush"),
            LineSubtle: H("DividerBrush"),
            Text: H("TextBrush"),
            Muted: H("TextMutedBrush"),
            Dim: H("TextFaintBrush"),
            Accent: H("AccentSolidBrush"),
            AccentHover: H("AccentSolidHoverBrush"),
            Cyan: H("AccentBrush"),
            Gold: H("WarmBrush"),
            Green: H("SuccessBrush"),
            Red: H("DangerBrush"),
            IsDark: true)
        {
            Chrome = ChromeStyle.Glass,
            SidebarText = H("TextSecondaryBrush"),
            SidebarSoft = H("TextMutedBrush"),
            SidebarMuted = H("TextMutedBrush"),
            SidebarSubtle = H("TextMutedBrush"),
            SidebarDim = H("TextFaintBrush"),
        };
    }
}
