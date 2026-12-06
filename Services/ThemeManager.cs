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

        // The glass is not a fixed palette: its colours come from the user's
        // appearance, so the definition is rebuilt from that each time.
        if (theme.Chrome == ChromeStyle.Glass)
            theme = GlassPalette.Definition(GlassTheme.Current);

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

        // Last, so the glass has the final word over the keys it shares with the
        // tokens; and when another style is worn, what the glass added is removed.
        if (theme.Chrome == ChromeStyle.Glass) GlassTheme.Write(res, GlassTheme.Current);
        else GlassTheme.Clear(res);
        GlassTheme.RaiseChanged();
        if (_font != null) ApplyFont(_font);
    }

    /// <summary>Writes a chrome style's radii, paddings and shadows.</summary>
    public static void ApplyShape(ChromeStyle style)
    {
        if (Application.Current == null) return;
        var res = Application.Current.Resources;
        foreach (var (key, value) in ThemeTokens.Shape(style))
            res[key] = value;
    }

    public const string GlassFont = "Segoe UI Variable Text, Segoe UI, Arial, sans-serif";
    static FontDefinition? _font;

    public static void ApplyFont(FontDefinition font)
    {
        _font = font;
        if (Application.Current == null) return;
        var res = Application.Current.Resources;
        // Glass wears Atelier's own font; the chosen font is kept for the other styles.
        res["AppFontFamily"] = new FontFamily(ChromeHost.Current == ChromeStyle.Glass
            ? GlassFont
            : font.FontFamilyString);
    }
}
