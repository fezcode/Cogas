using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Cogas.Models;

namespace Cogas.Services;

public static class ThemeManager
{
    public static void ApplyTheme(ThemeDefinition theme)
    {
        if (Application.Current == null) return;
        var res = Application.Current.Resources;

        // Switch the variant before the tokens so Fluent's built-in templates —
        // combo popups, text boxes, scrollbars, menus, tooltips — follow the palette
        // instead of staying light and rendering unreadable on a dark canvas.
        Application.Current.RequestedThemeVariant =
            theme.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;

        // The class goes on first, so the templates it selects are in place by the
        // time the tokens they read arrive.
        ChromeHost.Set(theme.Chrome);

        foreach (var (key, color) in ThemeTokens.Brushes(theme))
            res[key] = new SolidColorBrush(color);

        ApplyShape(theme.Chrome);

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

    /// <summary>Writes a chrome style's radii, paddings and shadows.</summary>
    public static void ApplyShape(ChromeStyle style)
    {
        if (Application.Current == null) return;
        var res = Application.Current.Resources;
        foreach (var (key, value) in ThemeTokens.Shape(style))
            res[key] = value;
    }

    public static void ApplyFont(FontDefinition font)
    {
        if (Application.Current == null) return;
        var res = Application.Current.Resources;
        res["AppFontFamily"] = new FontFamily(font.FontFamilyString);
    }
}
