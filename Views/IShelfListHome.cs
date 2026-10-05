using Cogas.ViewModels;

namespace Cogas.Views;

/// <summary>
/// A Big Picture home that shows shelves one at a time and the shelf's games as a
/// list — the Xbox 360's blades, the PS3's cross bar. The window decides what is
/// focused and shown; a home only draws it. Left / Right change shelf and Up /
/// Down move along the list in every home of this kind.
/// </summary>
internal interface IShelfListHome
{
    /// <summary>
    /// Shows <paramref name="current"/> of <paramref name="shelves"/> as the open
    /// shelf, or -1 for a search, which comes before all of them.
    /// <paramref name="direction"/> is which way to slide: -1, 0 or 1.
    /// </summary>
    void SetShelves(IReadOnlyList<BigPictureShelf> shelves, int current, string title, string subtitle, int direction);

    /// <summary>The open shelf's games; <paramref name="emptyText"/> when there are none.</summary>
    void SetList(IReadOnlyList<GameItemViewModel> games, string? emptyText);

    void SetFocus(int index);

    /// <summary>Rows in view at once, for Page Up / Down.</summary>
    int VisibleRows { get; }

    bool IsVisible { get; set; }
}
