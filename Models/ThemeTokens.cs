using Avalonia;
using Avalonia.Media;

namespace Cogas.Models;

/// <summary>
/// Turns a theme into the values the app's resources are filled with.
///
/// Kept free of <c>Application</c> so the decisions can be tested without a window:
/// <see cref="Cogas.Services.ThemeManager"/> only writes what this returns.
/// </summary>
public static class ThemeTokens
{
    /// <summary>Every brush a theme defines, by resource key.</summary>
    public static IReadOnlyDictionary<string, Color> Brushes(ThemeDefinition theme)
    {
        var b = new Dictionary<string, Color>(StringComparer.Ordinal);

        void Set(string key, string hex)
        {
            // A malformed colour leaves the key out, so the built-in default stays.
            if (Color.TryParse(hex, out var c)) b[key] = c;
        }

        void SetAlpha(string key, string hex, double alpha)
        {
            if (!Color.TryParse(hex, out var c)) return;
            var a = (byte)(Math.Clamp(alpha, 0.0, 1.0) * 255);
            b[key] = Color.FromArgb(a, c.R, c.G, c.B);
        }

        Set("Bg0", theme.Bg0);
        // The page colour where something must hide what is behind it. A style
        // whose pages are clear (the glass, Binder) lends its popup colour.
        if (Color.TryParse(theme.Bg0, out var page) && page.A == 255) b["BgSolid"] = page;
        else if (Color.TryParse(theme.BgElevated, out var raised))
            b["BgSolid"] = Color.FromRgb(raised.R, raised.G, raised.B);
        Set("BgSidebar", theme.BgSidebar);
        Set("BgTopBar", theme.BgTopBar);
        Set("BgElevated", theme.BgElevated);
        Set("Surface", theme.Surface);
        Set("SurfaceHover", theme.SurfaceHover);
        Set("SurfaceActive", theme.SurfaceActive);

        Set("Line", theme.Line);
        Set("LineBright", theme.LineBright);
        Set("LineSubtle", theme.LineSubtle);

        Set("Text", theme.Text);
        Set("Muted", theme.Muted);
        Set("Dim", theme.Dim);

        Set("Accent", theme.Accent);
        Set("AccentHover", theme.AccentHover);
        Set("AccentActive", theme.Accent);
        Set("OnAccent", theme.OnAccent);
        SetAlpha("AccentMuted", theme.Accent, 0.15);

        // Highlight/Accent color (Cyan / Theme Accent)
        Set("Cyan", theme.Cyan);
        Set("SidebarAccent", theme.SidebarAccent ?? theme.Cyan);
        SetAlpha("CyanHover", theme.Cyan, 0.85);
        SetAlpha("CyanMuted", theme.Cyan, 0.15);

        Set("Gold", theme.Gold);
        SetAlpha("GoldMuted", theme.Gold, 0.15);

        Set("Green", theme.Green);
        SetAlpha("GreenMuted", theme.Green, 0.15);

        Set("Red", theme.Red);
        SetAlpha("RedMuted", theme.Red, 0.15);

        // Sidebar dynamic states. On a dark palette the sidebar is already near-black,
        // so the same white overlays read as too faint — they get a little more lift.
        SetAlpha("SidebarHover", "#FFFFFF", theme.IsDark ? 0.10 : 0.08);
        SetAlpha("SidebarSelected", "#FFFFFF", theme.IsDark ? 0.18 : 0.15);
        // A black inner edge disappears against a near-black sidebar, so dark palettes
        // get a faint light edge instead.
        if (theme.IsDark) SetAlpha("SidebarBorder", "#FFFFFF", 0.08);
        else SetAlpha("SidebarBorder", "#000000", 0.25);
        SetAlpha("SidebarDivider", "#FFFFFF", theme.IsDark ? 0.12 : 0.10);

        // Ink for things drawn on the sidebar. Every palette so far has a dark
        // sidebar and shares these; a palette with a light one names its own.
        Set("SidebarStrong", theme.SidebarStrong ?? "#FFFFFF");
        Set("SidebarText", theme.SidebarText ?? "#D0E3DA");
        Set("SidebarSoft", theme.SidebarSoft ?? "#A8BBB1");
        Set("SidebarMuted", theme.SidebarMuted ?? "#7F9489");
        Set("SidebarSubtle", theme.SidebarSubtle ?? "#8FA89B");
        Set("SidebarDim", theme.SidebarDim ?? "#5F7268");
        Set("SidebarWash", theme.SidebarWash ?? "#1AFFFFFF");
        Set("SidebarWashStrong", theme.SidebarWashStrong ?? "#26FFFFFF");
        Set("SidebarFaint", theme.SidebarFaint ?? "#80FFFFFF");

        // Fluent resolves input text, placeholders and backgrounds from its own
        // variant-scoped brushes, not from the setters above — so on a variant switch
        // a text box could end up with light-variant ink on a light palette, or the
        // reverse, and the typed text disappeared. Pinning these to the palette makes
        // the theme authoritative and removes that whole class of bug.
        foreach (var key in new[]
                 {
                     "TextControlForeground", "TextControlForegroundPointerOver",
                     "TextControlForegroundFocused", "TextControlForegroundDisabled",
                     "ComboBoxForeground", "ComboBoxForegroundPointerOver",
                     "ComboBoxForegroundPressed", "ComboBoxForegroundFocused",
                     "ComboBoxDropDownForeground", "ComboBoxItemForeground",
                 })
            Set(key, theme.Text);

        // Placeholders take Muted, not Dim. Dim is tuned for decorative captions and
        // lands around 2.8:1 on a light canvas — legible enough for a hint you already
        // know, not for one you are reading for the first time.
        foreach (var key in new[]
                 {
                     "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver",
                     "TextControlPlaceholderForegroundFocused", "ComboBoxPlaceHolderForeground",
                 })
            Set(key, theme.Muted);

        foreach (var key in new[]
                 {
                     "TextControlBackground", "TextControlBackgroundPointerOver",
                     "TextControlBackgroundFocused", "ComboBoxBackground",
                     "ComboBoxBackgroundPointerOver", "ComboBoxBackgroundPressed",
                 })
            Set(key, theme.Surface);

        Set("ComboBoxDropDownBackground", theme.BgElevated);
        Set("TextControlBorderBrush", theme.Line);
        Set("TextControlBorderBrushPointerOver", theme.LineBright);
        Set("TextControlBorderBrushFocused", theme.Cyan);
        Set("ComboBoxBorderBrush", theme.Line);
        Set("ComboBoxBorderBrushPointerOver", theme.LineBright);

        return b;
    }

    /// <summary>
    /// Corner radii, paddings and shadows for a chrome style, by resource key.
    /// These are the values that differ between styles; a radius that is the same
    /// in every style stays a literal where it is used.
    /// </summary>
    public static IReadOnlyDictionary<string, object> Shape(ChromeStyle style) => style switch
    {
        // Binder's: rows and controls at 8, tiles at 12, cards and dialogs at 14,
        // no frame around the page.
        ChromeStyle.Finder => new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["RadiusControl"] = new CornerRadius(8),
            ["RadiusRow"] = new CornerRadius(8),
            ["RadiusTile"] = new CornerRadius(12),
            ["RadiusCard"] = new CornerRadius(14),
            ["RadiusHero"] = new CornerRadius(14),
            ["RadiusFrame"] = new CornerRadius(0),
            ["RadiusFrameTop"] = new CornerRadius(13, 13, 0, 0),
            ["RadiusFrameBottom"] = new CornerRadius(0, 0, 13, 13),
            ["ShadowFrame"] = new BoxShadows(),
            ["ShadowOverlay"] = BoxShadows.Parse("0 16 48 #66000000"),
            ["ShadowOverlayStrong"] = BoxShadows.Parse("0 24 64 #80000000"),
            ["PadControl"] = new Thickness(14, 7),
            ["PadCard"] = new Thickness(20),
        },
        // Atelier's own radii and paddings. It has no shadows anywhere, and no
        // frame around the page, so those tokens are empty.
        ChromeStyle.Glass => new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["RadiusControl"] = new CornerRadius(6),
            ["RadiusRow"] = new CornerRadius(8),
            ["RadiusTile"] = new CornerRadius(10),
            ["RadiusCard"] = new CornerRadius(12),
            ["RadiusHero"] = new CornerRadius(12),
            ["RadiusFrame"] = new CornerRadius(0),
            ["RadiusFrameTop"] = new CornerRadius(11, 11, 0, 0),
            ["RadiusFrameBottom"] = new CornerRadius(0, 0, 11, 11),
            ["ShadowFrame"] = new BoxShadows(),
            ["ShadowOverlay"] = new BoxShadows(),
            ["ShadowOverlayStrong"] = new BoxShadows(),
            ["PadControl"] = new Thickness(12, 6),
            ["PadCard"] = new Thickness(20),
        },
        _ => new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["RadiusControl"] = new CornerRadius(6),
            ["RadiusRow"] = new CornerRadius(8),
            ["RadiusTile"] = new CornerRadius(10),
            ["RadiusCard"] = new CornerRadius(12),
            ["RadiusHero"] = new CornerRadius(14),
            ["RadiusFrame"] = new CornerRadius(16),
            // One less than the frame, so a band inside it meets the 1px border cleanly.
            ["RadiusFrameTop"] = new CornerRadius(15, 15, 0, 0),
            ["RadiusFrameBottom"] = new CornerRadius(0, 0, 15, 15),
            ["ShadowFrame"] = BoxShadows.Parse("0 4 24 #33000000"),
            ["ShadowOverlay"] = BoxShadows.Parse("0 16 48 #66000000"),
            ["ShadowOverlayStrong"] = BoxShadows.Parse("0 24 64 #80000000"),
            ["PadControl"] = new Thickness(14, 8),
            ["PadCard"] = new Thickness(20),
        },
    };
}
