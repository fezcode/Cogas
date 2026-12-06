using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Keeps a window's OS backdrop in step with the chrome style being worn. Glass
/// asks for the material the user chose; Binder asks for acrylic; any other style
/// leaves the window as it was built. Where the backdrop cannot be had (no
/// composition, or the user asked for none) the base colour is painted opaque,
/// since a transparent window there would render black.
/// </summary>
public static class WindowMaterial
{
    static readonly string[] ButtonClasses = { "wb-left", "wb-right", "wb-windows" };

    public static void Attach(Window window)
    {
        var ownHint = window.TransparencyLevelHint;
        var ownBackground = window.Background;

        void SeeThrough(bool wanted, IReadOnlyList<WindowTransparencyLevel> hint, Color solid)
        {
            window.TransparencyLevelHint = wanted ? hint : new[] { WindowTransparencyLevel.None };
            // ClearType assumes an opaque background; on a see-through one it leaves
            // red and blue fringes on every glyph. Greyscale stays clean.
            RenderOptions.SetTextRenderingMode(window, TextRenderingMode.Antialias);
            bool clear = wanted && window.ActualTransparencyLevel != WindowTransparencyLevel.None;
            window.Background = clear ? Brushes.Transparent : new SolidColorBrush(solid);
        }

        void Sync()
        {
            var style = ChromeHost.Current;
            string? buttons = style == ChromeStyle.Finder
                ? "wb-" + FinderTheme.Current.WindowButtons.ToString().ToLowerInvariant()
                : null;
            foreach (var c in ButtonClasses) window.Classes.Set(c, c == buttons);

            switch (style)
            {
                case ChromeStyle.Glass:
                    var glass = GlassTheme.Current;
                    SeeThrough(glass.Material != BackdropMaterial.Solid, GlassTheme.Hints(glass.Material),
                        GlassPalette.Base(glass));
                    break;
                case ChromeStyle.Finder:
                    var finder = FinderTheme.Current;
                    var table = finder.IsDark(FinderTheme.SystemIsDark()) ? FinderPalette.Dark : FinderPalette.Light;
                    SeeThrough(!finder.ReduceTransparency,
                        new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur },
                        Color.Parse(table["WindowBackground"]));
                    break;
                default:
                    window.TransparencyLevelHint = ownHint;
                    window.Background = ownBackground;
                    break;
            }
        }

        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == TopLevel.ActualTransparencyLevelProperty) Sync();
        };
        ThemeManager.Applied += Sync;
        window.Closed += (_, _) => ThemeManager.Applied -= Sync;
        Sync();
    }

    /// <summary>
    /// Puts a dialog window on the glass as Atelier's dialogs are: content runs up
    /// under the system's title bar. Other styles leave dialogs as ordinary
    /// windows. Call once, from the constructor; a dialog is modal, so the style
    /// cannot change while it is open.
    /// </summary>
    public static void AttachDialog(Window window)
    {
        if (ChromeHost.Current != ChromeStyle.Glass) return;
        window.ExtendClientAreaToDecorationsHint = true;
        window.ExtendClientAreaTitleBarHeightHint = -1;
        Attach(window);
    }
}
