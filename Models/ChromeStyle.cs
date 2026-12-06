namespace Cogas.Models;

/// <summary>
/// The structure a theme dresses the shell in, as distinct from its colours.
/// Classic is the full-height coloured sidebar beside a rounded content card.
/// </summary>
public enum ChromeStyle
{
    Classic,

    /// <summary>
    /// Atelier's: the whole window is tinted glass over the desktop, the sidebar is
    /// a pane of it, pages sit on it with no card frame, and nothing casts a shadow.
    /// </summary>
    Glass,

    /// <summary>
    /// Binder's: a floating rounded sidebar, a toolbar of pills, traffic-light
    /// window buttons, and pages sitting directly on an acrylic window.
    /// </summary>
    Finder,
}
