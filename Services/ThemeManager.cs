using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Cogas.Models;

namespace Cogas.Services;

public static class ThemeManager
{
    /// <summary>Raised after a theme has been written, so windows can re-pick their OS backdrop.</summary>
    public static event Action? Applied;

    public static void ApplyTheme(ThemeDefinition theme)
    {
        if (Application.Current == null) return;
        var res = Application.Current.Resources;

        // The glass is not a fixed palette: its colours come from the user's
        // appearance, so the definition is rebuilt from that each time.
        if (theme.Chrome == ChromeStyle.Glass)
            theme = GlassPalette.Definition(GlassTheme.Current);
        else if (theme.Chrome == ChromeStyle.Finder)
            theme = FinderPalette.Definition(FinderTheme.Current, FinderTheme.SystemIsDark());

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

        // Last, so a style has the final word over the keys it shares with the
        // tokens. What the previous style added is removed first.
        ChromeKeys.Clear(res);
        if (theme.Chrome == ChromeStyle.Glass) GlassTheme.Write(res, GlassTheme.Current);
        else if (theme.Chrome == ChromeStyle.Finder) FinderTheme.Write(res, FinderTheme.Current, FinderTheme.SystemIsDark());
        if (_font != null) ApplyFont(_font);
        Applied?.Invoke();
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
    public const string FinderFont = "avares://Avalonia.Fonts.Inter/Assets#Inter, Segoe UI Variable Text, Segoe UI, sans-serif";
    static FontDefinition? _font;

    public static void ApplyFont(FontDefinition font)
    {
        _font = font;
        if (Application.Current == null) return;
        var res = Application.Current.Resources;
        // Glass and Binder wear their own apps' fonts; the chosen font is kept for Classic.
        res["AppFontFamily"] = new FontFamily(ChromeHost.Current switch
        {
            ChromeStyle.Glass => GlassFont,
            ChromeStyle.Finder => FinderFont,
            _ => font.FontFamilyString,
        });
    }
}
