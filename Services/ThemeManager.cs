using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Cogas.Models;

namespace Cogas.Services;

public static class ThemeManager
{
    public static void ApplyTheme(ThemeDefinition theme)
    {
        if (Application.Current == null) return;
        var res = Application.Current.Resources;

        SetBrush(res, "Bg0", theme.Bg0);
        SetBrush(res, "BgSidebar", theme.BgSidebar);
        SetBrush(res, "BgTopBar", theme.BgTopBar);
        SetBrush(res, "BgElevated", theme.BgElevated);
        SetBrush(res, "Surface", theme.Surface);
        SetBrush(res, "SurfaceHover", theme.SurfaceHover);
        SetBrush(res, "SurfaceActive", theme.SurfaceActive);

        SetBrush(res, "Line", theme.Line);
        SetBrush(res, "LineBright", theme.LineBright);
        SetBrush(res, "LineSubtle", theme.LineSubtle);

        SetBrush(res, "Text", theme.Text);
        SetBrush(res, "Muted", theme.Muted);
        SetBrush(res, "Dim", theme.Dim);

        SetBrush(res, "Accent", theme.Accent);
        SetBrush(res, "AccentHover", theme.AccentHover);
        SetBrush(res, "AccentActive", theme.Accent);
        SetAlphaBrush(res, "AccentMuted", theme.Accent, 0.15);

        // Highlight/Accent color (Cyan / Theme Accent)
        SetBrush(res, "Cyan", theme.Cyan);
        SetAlphaBrush(res, "CyanHover", theme.Cyan, 0.85);
        SetAlphaBrush(res, "CyanMuted", theme.Cyan, 0.15);

        SetBrush(res, "Gold", theme.Gold);
        SetAlphaBrush(res, "GoldMuted", theme.Gold, 0.15);

        SetBrush(res, "Green", theme.Green);
        SetAlphaBrush(res, "GreenMuted", theme.Green, 0.15);

        SetBrush(res, "Red", theme.Red);
        SetAlphaBrush(res, "RedMuted", theme.Red, 0.15);

        // Sidebar dynamic states
        SetAlphaBrush(res, "SidebarHover", "#FFFFFF", 0.08);
        SetAlphaBrush(res, "SidebarSelected", "#FFFFFF", 0.15);
        SetAlphaBrush(res, "SidebarBorder", "#000000", 0.25);
        SetAlphaBrush(res, "SidebarDivider", "#FFFFFF", 0.10);

        // Fluent Theme system accent overrides (for ComboBox, focus rings, etc.)
        try
        {
            var cyanColor = Color.Parse(theme.Cyan);
            res["SystemAccentColor"] = cyanColor;
            res["SystemControlHighlightAccentBrush"] = new SolidColorBrush(cyanColor);
            res["SystemControlHighlightListLowBrush"] = new SolidColorBrush(Color.FromArgb(20, cyanColor.R, cyanColor.G, cyanColor.B));
            res["SystemControlHighlightListMediumBrush"] = new SolidColorBrush(Color.FromArgb(40, cyanColor.R, cyanColor.G, cyanColor.B));
            res["SystemControlHighlightListAccentLowBrush"] = new SolidColorBrush(Color.FromArgb(30, cyanColor.R, cyanColor.G, cyanColor.B));
            res["SystemControlHighlightListAccentMediumBrush"] = new SolidColorBrush(Color.FromArgb(60, cyanColor.R, cyanColor.G, cyanColor.B));
            res["SystemControlHighlightListAccentHighBrush"] = new SolidColorBrush(Color.FromArgb(90, cyanColor.R, cyanColor.G, cyanColor.B));
        }
        catch { }
    }

    public static void ApplyFont(FontDefinition font)
    {
        if (Application.Current == null) return;
        var res = Application.Current.Resources;
        res["AppFontFamily"] = new FontFamily(font.FontFamilyString);
    }

    static void SetBrush(IResourceDictionary res, string key, string hex)
    {
        try
        {
            var color = Color.Parse(hex);
            res[key] = new SolidColorBrush(color);
        }
        catch
        {
            // ignore malformed color
        }
    }

    static void SetAlphaBrush(IResourceDictionary res, string key, string hex, double alpha)
    {
        try
        {
            var color = Color.Parse(hex);
            var a = (byte)(Math.Clamp(alpha, 0.0, 1.0) * 255);
            res[key] = new SolidColorBrush(Color.FromArgb(a, color.R, color.G, color.B));
        }
        catch
        {
            // ignore
        }
    }
}
