using Avalonia.Media;

namespace Cogas.Models;

public enum FinderThemeChoice { Dark, Light, Auto }

/// <summary>Where the window buttons sit under the Binder style, and what they look like.</summary>
public enum WindowButtonsPlacement
{
    /// <summary>Traffic lights at the top of the sidebar.</summary>
    Left,
    /// <summary>Traffic lights at the right of the toolbar, mirrored.</summary>
    Right,
    /// <summary>Windows-style buttons at the right of the toolbar.</summary>
    Windows,
}

/// <summary>The appearance choices of the Binder theme, with Binder's defaults.</summary>
public sealed class FinderAppearance
{
    public FinderThemeChoice Theme { get; set; } = FinderThemeChoice.Dark;
    public string Accent { get; set; } = FinderPalette.DefaultAccent;
    public double WindowTransparency { get; set; } = 0.14;
    public double SidebarTransparency { get; set; } = 0.28;
    public bool ReduceTransparency { get; set; }
    public WindowButtonsPlacement WindowButtons { get; set; } = WindowButtonsPlacement.Left;

    public FinderAppearance Clone() => (FinderAppearance)MemberwiseClone();

    public FinderAppearance Normalised()
    {
        var a = Clone();
        a.WindowTransparency = Clamp01(a.WindowTransparency, 0.14);
        a.SidebarTransparency = Clamp01(a.SidebarTransparency, 0.28);
        if (!Enum.IsDefined(a.Theme)) a.Theme = FinderThemeChoice.Dark;
        if (!Enum.IsDefined(a.WindowButtons)) a.WindowButtons = WindowButtonsPlacement.Left;
        if (string.IsNullOrWhiteSpace(a.Accent) || !Color.TryParse(a.Accent, out _)) a.Accent = FinderPalette.DefaultAccent;
        return a;
    }

    public Color AccentColor => Color.TryParse(Accent, out var c) ? c : Color.Parse(FinderPalette.DefaultAccent);

    public bool IsDark(bool systemIsDark) =>
        Theme == FinderThemeChoice.Dark || (Theme == FinderThemeChoice.Auto && systemIsDark);

    public static FinderAppearance Load(Func<string, string?> get)
    {
        var a = new FinderAppearance();
        if (Enum.TryParse<FinderThemeChoice>(get("finder_theme"), true, out var t)) a.Theme = t;
        if (get("finder_accent") is { } accent) a.Accent = accent;
        a.WindowTransparency = Number(get("finder_window_transparency"), a.WindowTransparency);
        a.SidebarTransparency = Number(get("finder_sidebar_transparency"), a.SidebarTransparency);
        a.ReduceTransparency = get("finder_reduce_transparency") == "1";
        if (Enum.TryParse<WindowButtonsPlacement>(get("finder_window_buttons"), true, out var w)) a.WindowButtons = w;
        return a.Normalised();
    }

    public void Save(Action<string, string?> set)
    {
        var a = Normalised();
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        set("finder_theme", a.Theme.ToString());
        set("finder_accent", a.Accent);
        set("finder_window_transparency", a.WindowTransparency.ToString("0.###", inv));
        set("finder_sidebar_transparency", a.SidebarTransparency.ToString("0.###", inv));
        set("finder_reduce_transparency", a.ReduceTransparency ? "1" : "0");
        set("finder_window_buttons", a.WindowButtons.ToString());
    }

    public bool Same(FinderAppearance o) =>
        Theme == o.Theme && AccentColor == o.AccentColor && ReduceTransparency == o.ReduceTransparency &&
        WindowButtons == o.WindowButtons &&
        Math.Abs(WindowTransparency - o.WindowTransparency) < 0.0005 &&
        Math.Abs(SidebarTransparency - o.SidebarTransparency) < 0.0005;

    static double Clamp01(double v, double fallback) => double.IsFinite(v) ? Math.Clamp(v, 0, 1) : fallback;

    static double Number(string? text, double fallback) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : fallback;
}

/// <summary>
/// Binder's colours, carried over value for value from its ThemePalette: Dark
/// follows Finder's dark look, Light its light one. Free of <c>Application</c> so
/// the numbers can be tested; <see cref="Cogas.Services.FinderTheme"/> writes them.
/// </summary>
public static class FinderPalette
{
    public const string DefaultAccent = "#B8327A";

    public static readonly IReadOnlyList<(string Name, Color Color)> Accents = new[]
    {
        ("Magenta",  Color.Parse("#B8327A")),
        ("Blue",     Color.Parse("#0A84FF")),
        ("Purple",   Color.Parse("#BF5AF2")),
        ("Pink",     Color.Parse("#FF375F")),
        ("Orange",   Color.Parse("#FF9F0A")),
        ("Green",    Color.Parse("#30D158")),
        ("Graphite", Color.Parse("#8E8E93")),
    };

    /// <summary>
    /// The text colour for a selected row on the accent: white, or near-black when
    /// the accent is so light that white text would be hard to read.
    /// </summary>
    public static string TextOn(string accentHex)
    {
        if (accentHex is not { Length: 7 } || accentHex[0] != '#'
            || !uint.TryParse(accentHex.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint rgb)) return "#FFFFFF";
        static double Channel(uint c) { double s = c / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        double l = 0.2126 * Channel((rgb >> 16) & 0xFF) + 0.7152 * Channel((rgb >> 8) & 0xFF) + 0.0722 * Channel(rgb & 0xFF);
        return l > 0.45 ? "#1D1D1F" : "#FFFFFF";
    }

    public static IReadOnlyDictionary<string, string> Dark { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["WindowBackground"] = "#1C1C1E",
        ["ContentBackground"] = "#1E1E20",
        ["SidebarBackground"] = "#2A2A2D",
        ["SidebarBorder"] = "#3A3A3D",
        ["SidebarSelected"] = "#3A3A3C",
        ["SidebarHover"] = "#323235",
        ["PillBackground"] = "#2C2C2E",
        ["PillBorder"] = "#3A3A3D",
        ["PillHover"] = "#38383B",
        ["RowBand"] = "#29292C",
        ["RowHover"] = "#323236",
        ["Divider"] = "#333336",
        ["PrimaryText"] = "#EBEBF0",
        ["SecondaryText"] = "#98989F",
        ["HeaderText"] = "#A1A1A6",
        ["DisabledText"] = "#5A5A5F",
        ["DetailText"] = "#A3A3A8",
        ["InactiveButtonFill"] = "#4A4A4D",
        ["ButtonBackgroundPointerOver"] = "#38383B",
        ["ButtonBackgroundPressed"] = "#303033",
        ["ButtonForeground"] = "#EBEBF0",
        ["ButtonForegroundPointerOver"] = "#FFFFFF",
        ["ButtonForegroundPressed"] = "#D0D0D6",
        ["ButtonForegroundDisabled"] = "#5A5A5F",
        ["ColumnBackground"] = "#222225",
        ["CardBackground"] = "#202023",
        ["PopupBackground"] = "#2C2C2E",
        ["PopupBorder"] = "#3A3A3D",
        ["SecondaryButton"] = "#3A3A3D",
        ["BannerBackground"] = "#3A2A2E",
        ["BannerBorder"] = "#6A3A44",
        ["TagDotStroke"] = "#1E1E20",
        ["Grip"] = "#50FFFFFF",
        ["CloudSynced"] = "#30D158",
        ["PrefsBackground"] = "#2A2A2D",
        ["PrefsBand"] = "#232326",
        ["PrefsScrim"] = "#73000000",
    };

    public static IReadOnlyDictionary<string, string> Light { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["WindowBackground"] = "#F6F6F7",
        ["ContentBackground"] = "#FFFFFF",
        ["SidebarBackground"] = "#E6E6E9",
        ["SidebarBorder"] = "#D2D2D7",
        ["SidebarSelected"] = "#D9D9DE",
        ["SidebarHover"] = "#E0E0E5",
        ["PillBackground"] = "#FFFFFF",
        ["PillBorder"] = "#D5D5DA",
        ["PillHover"] = "#EDEDF0",
        ["RowBand"] = "#EDEDF0",
        ["RowHover"] = "#E4E4E9",
        ["Divider"] = "#E1E1E5",
        ["PrimaryText"] = "#1D1D1F",
        ["SecondaryText"] = "#6E6E73",
        ["HeaderText"] = "#6E6E73",
        ["DisabledText"] = "#B0B0B5",
        ["DetailText"] = "#6E6E73",
        ["InactiveButtonFill"] = "#CFCFD3",
        ["ButtonBackgroundPointerOver"] = "#E3E3E8",
        ["ButtonBackgroundPressed"] = "#D8D8DD",
        ["ButtonForeground"] = "#1D1D1F",
        ["ButtonForegroundPointerOver"] = "#000000",
        ["ButtonForegroundPressed"] = "#3A3A3C",
        ["ButtonForegroundDisabled"] = "#B0B0B5",
        ["ColumnBackground"] = "#FFFFFF",
        ["CardBackground"] = "#FFFFFF",
        ["PopupBackground"] = "#FFFFFF",
        ["PopupBorder"] = "#D5D5DA",
        ["SecondaryButton"] = "#E5E5EA",
        ["BannerBackground"] = "#FDECEE",
        ["BannerBorder"] = "#F2B8BF",
        ["TagDotStroke"] = "#FFFFFF",
        ["Grip"] = "#40000000",
        ["CloudSynced"] = "#248A3D",
        ["PrefsBackground"] = "#F2F2F4",
        ["PrefsBand"] = "#E7E7EA",
        ["PrefsScrim"] = "#40000000",
    };

    static string Rgb(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Every <c>Finder.*</c> brush colour, by resource key.</summary>
    public static IReadOnlyDictionary<string, Color> Colors(FinderAppearance appearance, bool systemIsDark)
    {
        var a = appearance.Normalised();
        var table = a.IsDark(systemIsDark) ? Dark : Light;
        var c = new Dictionary<string, Color>(StringComparer.Ordinal);
        foreach (var (key, hex) in table) c["Finder." + key] = Color.Parse(hex);

        var accent = a.AccentColor;
        c["Finder.AccentBrush"] = accent;
        c["Finder.SelectedText"] = Color.Parse(TextOn(Rgb(accent)));

        // Binder tints its acrylic at 1 - transparency; here that is how much of
        // the window colour is painted over the blur.
        Color Over(string key, double transparency)
        {
            var solid = Color.Parse(table[key]);
            double alpha = a.ReduceTransparency ? 1 : 1 - transparency;
            return Color.FromArgb((byte)Math.Round(alpha * 255), solid.R, solid.G, solid.B);
        }
        c["Finder.WindowBrush"] = Over("WindowBackground", a.WindowTransparency);
        c["Finder.SidebarBrush"] = Over("SidebarBackground", a.SidebarTransparency);
        return c;
    }

    /// <summary>Binder expressed as a Cogas theme, so every existing view follows it.</summary>
    public static ThemeDefinition Definition(FinderAppearance appearance, bool systemIsDark)
    {
        var a = appearance.Normalised();
        bool dark = a.IsDark(systemIsDark);
        var t = dark ? Dark : Light;
        string accent = Rgb(a.AccentColor);
        var lift = dark ? Avalonia.Media.Colors.White : Avalonia.Media.Colors.Black;
        string hover = Rgb(GlassPalette.Mix(a.AccentColor, lift, 0.10));

        return new ThemeDefinition(
            Key: "binder-finder",
            Name: "Binder",
            Description: "Floating sidebar, pill toolbar and traffic lights, from Binder",
            PaletteLabel: "SIGNATURE",
            // Pages and their bands sit directly on the window, as Binder's do.
            Bg0: "#00000000",
            BgSidebar: t["SidebarBackground"],
            BgTopBar: "#00000000",
            BgElevated: t["PopupBackground"],
            Surface: t["PillBackground"],
            SurfaceHover: t["PillHover"],
            SurfaceActive: t["ButtonBackgroundPressed"],
            Line: t["PillBorder"],
            LineBright: t["SidebarBorder"],
            LineSubtle: t["Divider"],
            Text: t["PrimaryText"],
            Muted: t["SecondaryText"],
            Dim: t["DisabledText"],
            Accent: accent,
            AccentHover: hover,
            Cyan: accent,
            // Binder has no warning or error ink of its own; these are the system
            // colours its other accents come from.
            Gold: dark ? "#FF9F0A" : "#C93400",
            Green: t["CloudSynced"],
            Red: dark ? "#FF453A" : "#D70015",
            IsDark: dark,
            OnAccent: TextOn(accent))
        {
            Chrome = ChromeStyle.Finder,
            SidebarStrong = t["PrimaryText"],
            SidebarText = t["PrimaryText"],
            SidebarSoft = t["SecondaryText"],
            SidebarMuted = t["SecondaryText"],
            SidebarSubtle = t["SecondaryText"],
            SidebarDim = t["DisabledText"],
            SidebarWash = dark ? "#1AFFFFFF" : "#14000000",
            SidebarWashStrong = dark ? "#26FFFFFF" : "#1F000000",
            SidebarFaint = dark ? "#80FFFFFF" : "#80000000",
        };
    }
}
