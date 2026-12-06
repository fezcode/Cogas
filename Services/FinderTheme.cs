using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Binder's look, written into the app's resources: the <c>Finder.*</c> brushes
/// its chrome reads, and the Fluent keys Binder itself overrides. The colours
/// come from <see cref="FinderPalette"/>.
/// </summary>
public static class FinderTheme
{
    public static FinderAppearance Current { get; private set; } = new();

    /// <summary>Remembers an appearance without applying it; the next theme apply uses it.</summary>
    public static void Set(FinderAppearance appearance) => Current = appearance.Normalised();

    /// <summary>Sets the appearance and, if Binder is what the app is wearing, redraws it.</summary>
    public static void Apply(FinderAppearance appearance)
    {
        Set(appearance);
        if (ChromeHost.Current == ChromeStyle.Finder)
            ThemeManager.ApplyTheme(FinderPalette.Definition(Current, SystemIsDark()));
    }

    /// <summary>Whether Windows itself is in dark mode, for the Auto choice.</summary>
    public static bool SystemIsDark() =>
        Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant != PlatformThemeVariant.Light;

    public static void Write(IResourceDictionary r, FinderAppearance appearance, bool systemIsDark)
    {
        var a = appearance.Normalised();
        void Put(string key, object value) => ChromeKeys.Put(r, key, value);

        foreach (var (key, color) in FinderPalette.Colors(a, systemIsDark))
            Put(key, new SolidColorBrush(color));

        object B(string key) => r["Finder." + key]!;
        var accent = a.AccentColor;
        var soft = new SolidColorBrush(Color.FromArgb(0x33, accent.R, accent.G, accent.B));

        foreach (var (key, value) in new (string, object)[]
        {
            // The sidebar washes are white overlays by default, which vanish on
            // Binder's light sidebar; these are its own.
            ("SidebarHover", B("SidebarHover")), ("SidebarSelected", B("SidebarSelected")),
            ("SidebarBorder", B("SidebarBorder")), ("SidebarDivider", B("Divider")),
            ("AccentMuted", soft), ("CyanMuted", soft),

            // Binder's own overrides of the stock button colours, by the same keys.
            ("ButtonBackground", B("PillBackground")),
            ("ButtonBackgroundPointerOver", B("ButtonBackgroundPointerOver")),
            ("ButtonBackgroundPressed", B("ButtonBackgroundPressed")),
            ("ButtonForeground", B("ButtonForeground")),
            ("ButtonForegroundPointerOver", B("ButtonForegroundPointerOver")),
            ("ButtonForegroundPressed", B("ButtonForegroundPressed")),
            ("ButtonForegroundDisabled", B("ButtonForegroundDisabled")),
            ("ButtonBorderBrush", B("PillBorder")), ("ButtonBorderBrushPointerOver", B("PillBorder")),
            ("ButtonBorderBrushPressed", B("PillBorder")),

            ("ComboBoxDropDownBackground", B("PopupBackground")), ("ComboBoxDropDownBorderBrush", B("PopupBorder")),
            ("MenuFlyoutPresenterBackground", B("PopupBackground")), ("MenuFlyoutPresenterBorderBrush", B("PopupBorder")),
            ("MenuFlyoutItemBackgroundPointerOver", B("RowHover")), ("MenuFlyoutItemBackgroundPressed", B("RowHover")),
            ("FlyoutPresenterBackground", B("PopupBackground")), ("FlyoutBorderThemeBrush", B("PopupBorder")),
            ("ToolTipBackground", B("PopupBackground")), ("ToolTipBorderBrush", B("PopupBorder")),
            ("ToolTipForeground", B("PrimaryText")),
            ("SystemControlHighlightListLowBrush", B("RowHover")), ("SystemControlHighlightListMediumBrush", B("RowHover")),
            ("SystemControlHighlightListAccentLowBrush", soft), ("SystemControlHighlightListAccentMediumBrush", soft),
            ("SystemControlHighlightListAccentHighBrush", soft),
        })
            Put(key, value);

        // Context menus radius 10; controls 8.
        Put("ControlCornerRadius", new CornerRadius(8));
        Put("OverlayCornerRadius", new CornerRadius(10));

        Put("SystemAccentColor", accent);
        Put("SystemAccentColorLight1", GlassPalette.Mix(accent, Colors.White, 0.15));
        Put("SystemAccentColorLight2", GlassPalette.Mix(accent, Colors.White, 0.30));
        Put("SystemAccentColorLight3", GlassPalette.Mix(accent, Colors.White, 0.45));
        Put("SystemAccentColorDark1", GlassPalette.Mix(accent, Colors.Black, 0.15));
        Put("SystemAccentColorDark2", GlassPalette.Mix(accent, Colors.Black, 0.30));
        Put("SystemAccentColorDark3", GlassPalette.Mix(accent, Colors.Black, 0.45));
    }
}
