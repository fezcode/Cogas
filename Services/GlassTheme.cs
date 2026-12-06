using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Atelier's look, written into the app's resources: the <c>Atelier.*</c> brushes
/// its styles read, and the Fluent keys its own controls pick up. The colours come
/// from <see cref="GlassPalette"/>. Everything written here is taken away again by
/// <see cref="Clear"/>, so nothing of the glass is left in another theme.
/// </summary>
public static class GlassTheme
{
    public static GlassAppearance Current { get; private set; } = new();

    /// <summary>Raised when the glass is written or cleared, so windows can re-pick their OS backdrop.</summary>
    public static event Action? Changed;

    // Keys the glass added that were not in the dictionary before. Keys that were
    // there already belong to the theme tokens, which every theme rewrites.
    static readonly HashSet<string> Added = new(StringComparer.Ordinal);

    /// <summary>Remembers an appearance without applying it; the next theme apply uses it.</summary>
    public static void Set(GlassAppearance appearance) => Current = appearance.Normalised();

    /// <summary>Sets the appearance and, if the glass is what the app is wearing, redraws it.</summary>
    public static void Apply(GlassAppearance appearance)
    {
        Set(appearance);
        if (ChromeHost.Current == ChromeStyle.Glass)
            ThemeManager.ApplyTheme(GlassPalette.Definition(Current));
    }

    internal static void RaiseChanged() => Changed?.Invoke();

    public static void Write(IResourceDictionary r, GlassAppearance appearance)
    {
        var a = appearance.Normalised();
        double g = a.Glassiness, c = a.ColorLevel;
        var tint = a.TintColor;
        var white = Colors.White;

        void Put(string key, object value)
        {
            if (!r.ContainsKey(key)) Added.Add(key);
            r[key] = value;
        }

        foreach (var (key, color) in GlassPalette.Colors(a))
            Put(key, new SolidColorBrush(color));

        // The icon's iridescence: pink at one end, sky at the other, the tint between.
        Put("Atelier.AccentGradientBrush", new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(GlassPalette.Mix(tint, GlassPalette.Pink, 0.40), 0),
                new GradientStop(GlassPalette.Mix(tint, white, 0.12), 0.5),
                new GradientStop(GlassPalette.Mix(tint, GlassPalette.Sky, 0.50), 1),
            },
        });

        // Frost across the whole window: a white glint top-left fading out, then a
        // faint sky-and-peach caustic in the far corner, scaled by glassiness.
        Put("Atelier.SheenBrush", new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(GlassPalette.White(0.10 * g), 0),
                new GradientStop(GlassPalette.Alpha(GlassPalette.Mix(tint, white, 0.4), 0.05 * g * (0.4 + c)), 0.25),
                new GradientStop(GlassPalette.White(0), 0.55),
                new GradientStop(GlassPalette.Alpha(GlassPalette.Sky, 0.05 * g * (0.3 + c)), 0.82),
                new GradientStop(GlassPalette.Alpha(GlassPalette.Peach, 0.07 * g * (0.3 + c)), 1),
            },
        });

        // Edge light on cards and pills: bright along the top, as glass catches it.
        Put("Atelier.RimBrush", new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(GlassPalette.White(0.10 + 0.22 * g), 0),
                new GradientStop(GlassPalette.White(0.04 + 0.04 * g), 0.6),
                new GradientStop(GlassPalette.White(0.03 + 0.03 * g), 1),
            },
        });

        // Fluent's own controls (combo boxes, text boxes, flyouts, sliders) pick these up.
        var card = r["Atelier.CardBrush"]!;
        var hover = r["Atelier.CardHoverBrush"]!;
        var pressed = r["Atelier.CardPressedBrush"]!;
        var stroke = r["Atelier.StrokeBrush"]!;
        var strong = r["Atelier.StrokeStrongBrush"]!;
        var popup = r["Atelier.PopupBrush"]!;
        var popupStroke = r["Atelier.PopupStrokeBrush"]!;
        var soft = r["Atelier.AccentSoftBrush"]!;
        var accentBrush = r["Atelier.AccentBrush"]!;
        var text = r["Atelier.TextBrush"]!;

        foreach (var (key, value) in new (string, object)[]
        {
            ("ButtonBackground", card), ("ButtonBackgroundPointerOver", hover), ("ButtonBackgroundPressed", pressed),
            ("ButtonBorderBrush", stroke), ("ButtonBorderBrushPointerOver", strong), ("ButtonBorderBrushPressed", stroke),
            ("ButtonForeground", text), ("ButtonForegroundPointerOver", text), ("ButtonForegroundPressed", text),
            ("ToggleButtonBackground", card), ("ToggleButtonBackgroundPointerOver", hover), ("ToggleButtonBackgroundPressed", pressed),
            ("ToggleButtonBackgroundChecked", soft), ("ToggleButtonBackgroundCheckedPointerOver", soft), ("ToggleButtonBackgroundCheckedPressed", soft),
            ("ToggleButtonBorderBrushChecked", r["Atelier.AccentStrokeBrush"]!), ("ToggleButtonForegroundChecked", text),
            ("ToggleButtonForegroundCheckedPointerOver", text),
            ("TextControlBackground", card), ("TextControlBackgroundPointerOver", hover), ("TextControlBackgroundFocused", popup),
            ("TextControlBorderBrush", stroke), ("TextControlBorderBrushPointerOver", strong), ("TextControlBorderBrushFocused", accentBrush),
            ("TextControlForeground", text), ("TextControlForegroundFocused", text), ("TextControlForegroundPointerOver", text),
            ("ComboBoxBackground", card), ("ComboBoxBackgroundPointerOver", hover), ("ComboBoxBackgroundPressed", pressed),
            ("ComboBoxBorderBrush", stroke), ("ComboBoxBorderBrushPointerOver", strong),
            ("ComboBoxDropDownBackground", popup), ("ComboBoxDropDownBorderBrush", popupStroke),
            ("MenuFlyoutPresenterBackground", popup), ("MenuFlyoutPresenterBorderBrush", popupStroke),
            ("MenuFlyoutItemBackgroundPointerOver", hover), ("MenuFlyoutItemBackgroundPressed", pressed),
            ("MenuFlyoutSubItemBackgroundPointerOver", hover), ("MenuFlyoutSubItemBackgroundSubMenuOpened", hover),
            ("FlyoutPresenterBackground", popup), ("FlyoutBorderThemeBrush", popupStroke),
            ("ToolTipBackground", popup), ("ToolTipBorderBrush", popupStroke), ("ToolTipForeground", text),
            ("SystemControlHighlightListAccentLowBrush", soft), ("SystemControlHighlightListAccentMediumBrush", soft),
            ("SystemControlHighlightListAccentHighBrush", soft), ("SystemControlHighlightListLowBrush", hover),
            ("SystemControlHighlightListMediumBrush", pressed),
            // Cogas's own soft-accent washes follow Atelier's.
            ("AccentMuted", soft), ("CyanMuted", soft),
        })
            Put(key, value);

        // Atelier's rounding for Fluent's own controls and for popups, which are
        // windows of their own and so cannot be reached by a style on the main one.
        Put("ControlCornerRadius", new CornerRadius(6));
        Put("OverlayCornerRadius", new CornerRadius(10));
        Put("ToolTipBorderThemePadding", new Thickness(10, 6));

        // Sliders, check boxes and focus rings come off the Fluent accent. Atelier
        // retints its Fluent palette; Cogas declares none (doing so would recolour
        // those controls in the other dark themes too), so the accent colours the
        // palette would have produced are written directly.
        var fluentAccent = GlassPalette.Mix(tint, white, 0.12);
        Put("SystemAccentColor", fluentAccent);
        Put("SystemAccentColorLight1", GlassPalette.Mix(fluentAccent, white, 0.15));
        Put("SystemAccentColorLight2", GlassPalette.Mix(fluentAccent, white, 0.30));
        Put("SystemAccentColorLight3", GlassPalette.Mix(fluentAccent, white, 0.45));
        Put("SystemAccentColorDark1", GlassPalette.Mix(fluentAccent, Colors.Black, 0.15));
        Put("SystemAccentColorDark2", GlassPalette.Mix(fluentAccent, Colors.Black, 0.30));
        Put("SystemAccentColorDark3", GlassPalette.Mix(fluentAccent, Colors.Black, 0.45));
    }

    /// <summary>Removes every key the glass added. Keys it only overwrote are the next theme's to rewrite.</summary>
    public static void Clear(IResourceDictionary r)
    {
        foreach (var key in Added) r.Remove(key);
        Added.Clear();
    }

    /// <summary>
    /// Keeps a window's OS backdrop in step with the glass. While another style is
    /// worn the window keeps what it was built with. Without composition (or with
    /// Solid) the base colour is painted opaque, since a transparent window there
    /// would render black.
    /// </summary>
    public static void Attach(Window window)
    {
        var ownHint = window.TransparencyLevelHint;
        var ownBackground = window.Background;

        void Sync()
        {
            if (ChromeHost.Current != ChromeStyle.Glass)
            {
                window.TransparencyLevelHint = ownHint;
                window.Background = ownBackground;
                return;
            }

            window.TransparencyLevelHint = Hints(Current.Material);
            // ClearType assumes an opaque background; on a see-through one it leaves
            // red and blue fringes on every glyph. Greyscale stays clean.
            RenderOptions.SetTextRenderingMode(window, TextRenderingMode.Antialias);
            bool seeThrough = Current.Material != BackdropMaterial.Solid
                && window.ActualTransparencyLevel != WindowTransparencyLevel.None;
            window.Background = seeThrough ? Brushes.Transparent : new SolidColorBrush(GlassPalette.Base(Current));
        }

        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == TopLevel.ActualTransparencyLevelProperty) Sync();
        };
        Changed += Sync;
        window.Closed += (_, _) => Changed -= Sync;
        Sync();
    }

    /// <summary>
    /// Puts a dialog window on the glass as Atelier's dialogs are: content runs
    /// up under the system's title bar. Call once, from the constructor; a dialog
    /// is modal, so the style cannot change while it is open.
    /// </summary>
    public static void AttachDialog(Window window)
    {
        if (ChromeHost.Current != ChromeStyle.Glass) return;
        window.ExtendClientAreaToDecorationsHint = true;
        window.ExtendClientAreaTitleBarHeightHint = -1;
        Attach(window);
    }

    static IReadOnlyList<WindowTransparencyLevel> Hints(BackdropMaterial m) => m switch
    {
        BackdropMaterial.Mica => new[] { WindowTransparencyLevel.Mica, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur },
        BackdropMaterial.Acrylic => new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur },
        BackdropMaterial.Blur => new[] { WindowTransparencyLevel.Blur, WindowTransparencyLevel.AcrylicBlur },
        _ => new[] { WindowTransparencyLevel.None },
    };
}
