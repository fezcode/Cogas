namespace Cogas.Models;

/// <summary>
/// Big Picture's row of game tiles, as numbers: where each tile stands along the
/// row, and how far the row is scrolled so the focused tile stays in view. Tiles
/// start <see cref="Inset"/> in from the screen's left edge (lined up with the
/// text above) and the row may scroll until the last tile sits the same inset
/// from the right edge.
/// </summary>
public sealed class TileStrip
{
    public double Tile { get; }
    public double Gap { get; }
    public double Viewport { get; }
    public double Inset { get; }

    public TileStrip(double tile, double gap, double viewport, double inset)
    {
        Tile = tile;
        Gap = gap;
        Viewport = viewport;
        Inset = inset;
    }

    /// <summary>The left edge of tile <paramref name="index"/> in the unscrolled row.</summary>
    public double X(int index) => Inset + index * (Tile + Gap);

    public double ContentWidth(int count) =>
        count <= 0 ? 0 : 2 * Inset + count * Tile + (count - 1) * Gap;

    public double MaxOffset(int count) => Math.Max(0, ContentWidth(count) - Viewport);

    public double Clamp(double offset, int count) => Math.Clamp(offset, 0, MaxOffset(count));

    /// <summary>
    /// The scroll offset that brings <paramref name="focused"/> into view, moving as
    /// little as possible from <paramref name="offset"/>, and keeping half a
    /// neighbour showing past it so there is always a hint of what comes next.
    /// </summary>
    public double Follow(int focused, double offset, int count)
    {
        if (count <= 0 || focused < 0) return 0;
        focused = Math.Min(focused, count - 1);
        double peek = (Tile + Gap) / 2;
        double left = X(focused) - Inset - (focused > 0 ? peek : 0);
        double right = X(focused) + Tile + Inset + (focused < count - 1 ? peek : 0);
        if (left < offset) offset = left;
        else if (right > offset + Viewport) offset = right - Viewport;
        return Clamp(offset, count);
    }

    /// <summary>The offset after the wheel moves the row by <paramref name="delta"/> (positive is further right).</summary>
    public double Scroll(double offset, double delta, int count) => Clamp(offset + delta, count);

    /// <summary>How many whole tiles fit side by side (at least one), for Page Up/Down.</summary>
    public int VisibleCount => Math.Max(1, (int)((Viewport - 2 * Inset + Gap) / (Tile + Gap)));
}

/// <summary>
/// Which tile has focus in Big Picture. Left and right stop at the ends, like a
/// console's; there is nothing to wrap round to.
/// </summary>
public sealed class TileFocus
{
    public int Count { get; }

    /// <summary>The focused tile, or -1 when there are none.</summary>
    public int Index { get; private set; }

    public TileFocus(int count, int start = 0)
    {
        Count = Math.Max(0, count);
        Index = Count == 0 ? -1 : Math.Clamp(start, 0, Count - 1);
    }

    /// <summary>Moves by <paramref name="delta"/>, clamped to the row. True if focus moved.</summary>
    public bool Move(int delta) => Count > 0 && Select(Math.Clamp(Index + delta, 0, Count - 1));

    public bool Home() => Select(0);
    public bool End() => Select(Count - 1);

    /// <summary>Focuses a tile by index. False if it is out of range or already focused.</summary>
    public bool Select(int index)
    {
        if (Count == 0 || index < 0 || index >= Count || index == Index) return false;
        Index = index;
        return true;
    }
}
