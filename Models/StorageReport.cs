using System.Globalization;

namespace Cogas.Models;

/// <summary>One installed game's footprint: where it is, whose it is, how big.</summary>
public sealed record GameFootprint(string Title, GameSource Store, string? Drive, long Bytes);

/// <summary>How much of the game storage one store accounts for.</summary>
public sealed record StoreFootprint(GameSource Store, long Bytes, int Count, double Share);

/// <summary>How much of one drive the games take, as numbers.</summary>
public sealed record DriveFootprint(string Drive, long Bytes, int Count);

/// <summary>
/// The arithmetic behind the Storage page, kept apart from files and drives so it
/// can be tested: which drive a folder is on, the totals per store and per drive,
/// and how a byte count reads.
/// </summary>
public static class StorageReport
{
    /// <summary>
    /// The drive a path is on, as "C:" — or the share, as "\\server\share", for a
    /// network path. Null when the path is missing or not rooted.
    /// </summary>
    public static string? DriveOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            // Ubisoft writes its folders with forward slashes.
            var root = Path.GetPathRoot(path.Replace('/', '\\'));
            if (string.IsNullOrEmpty(root)) return null;
            root = root.TrimEnd('\\');
            return root.Length == 2 && root[1] == ':' ? root.ToUpperInvariant() : root;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Stores largest first, each with its share of all the bytes counted.</summary>
    public static List<StoreFootprint> ByStore(IEnumerable<GameFootprint> games)
    {
        var list = games.Where(g => g.Bytes > 0).ToList();
        long total = list.Sum(g => g.Bytes);
        return list
            .GroupBy(g => g.Store)
            .Select(g => new StoreFootprint(g.Key, g.Sum(x => x.Bytes), g.Count(),
                total > 0 ? (double)g.Sum(x => x.Bytes) / total : 0))
            .OrderByDescending(s => s.Bytes)
            .ThenBy(s => s.Store.DisplayName(), StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Drives in letter order, with what the games on each take.</summary>
    public static List<DriveFootprint> ByDrive(IEnumerable<GameFootprint> games) => games
        .Where(g => g.Drive != null && g.Bytes > 0)
        .GroupBy(g => g.Drive!, StringComparer.OrdinalIgnoreCase)
        .Select(g => new DriveFootprint(g.Key, g.Sum(x => x.Bytes), g.Count()))
        .OrderBy(d => d.Drive, StringComparer.OrdinalIgnoreCase)
        .ToList();

    /// <summary>
    /// A byte count the way Explorer writes it (1024-based): "850 MB", "41.3 GB",
    /// "1.24 TB". Three significant figures at most, so a column of them lines up
    /// in meaning if not in width.
    /// </summary>
    public static string Size(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB" };
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        // Below a megabyte is noise for a game; show it as a fraction of one.
        if (unit < 2) return string.Create(CultureInfo.CurrentCulture, $"{bytes / 1048576.0:0.0} MB");
        var format = value >= 100 ? "0" : value >= 10 ? "0.#" : "0.##";
        return value.ToString(format, CultureInfo.CurrentCulture) + " " + units[unit];
    }
}
