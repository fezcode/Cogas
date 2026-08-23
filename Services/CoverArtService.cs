using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// User-chosen cover art, which wins over whatever a store provided.
///
/// The picked file is copied into the app's own folder rather than referenced in
/// place, so moving or deleting the original does not blank the tile later. Each
/// copy gets a unique name because <see cref="CoverCache"/> memoizes by path —
/// reusing a name would keep serving the previous image for the rest of the session.
///
/// Overrides are keyed by normalized title, matching how the library merges a game
/// across stores, so one chosen image covers every copy of that game.
/// </summary>
public sealed class CoverArtService
{
    static readonly string[] AllowedExtensions = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };

    readonly Db _db;
    readonly string _dir;

    public CoverArtService(Db db, string dataDir)
    {
        _db = db;
        _dir = Path.Combine(dataDir, "covers", "custom");
        Directory.CreateDirectory(_dir);
    }

    public Dictionary<string, string> All() => _db.CoverOverridesAll();

    public string? Get(string title) => _db.CoverOverrideGet(TitleNormalizer.Normalize(title));

    public static bool IsSupported(string path) =>
        AllowedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Copies the image in and records it. Returns the stored path.</summary>
    public string Set(string title, string sourcePath)
    {
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("That image no longer exists.", sourcePath);
        if (!IsSupported(sourcePath))
            throw new NotSupportedException(
                $"{Path.GetExtension(sourcePath)} is not a supported image type. Use PNG, JPG, WEBP, BMP or GIF.");

        var key = TitleNormalizer.Normalize(title);
        var ext = Path.GetExtension(sourcePath).ToLowerInvariant();
        var stored = Path.Combine(_dir, $"{Slug(key)}-{Guid.NewGuid():N}{ext}");

        File.Copy(sourcePath, stored, overwrite: true);

        var previous = _db.CoverOverrideGet(key);
        _db.CoverOverrideSet(key, stored);
        DeleteStored(previous);
        return stored;
    }

    /// <summary>Drops the override and its copied file, restoring the store's art.</summary>
    public void Clear(string title)
    {
        var key = TitleNormalizer.Normalize(title);
        var previous = _db.CoverOverrideGet(key);
        _db.CoverOverrideRemove(key);
        DeleteStored(previous);
    }

    void DeleteStored(string? path)
    {
        // Only ever delete our own copies, never a file the user pointed at.
        if (path == null) return;
        if (!path.StartsWith(_dir, StringComparison.OrdinalIgnoreCase)) return;
        try { File.Delete(path); } catch { /* a locked file is not worth failing over */ }
    }

    static string Slug(string normalizedTitle)
    {
        var chars = normalizedTitle
            .Select(c => char.IsLetterOrDigit(c) ? c : '-')
            .ToArray();
        var s = new string(chars).Trim('-');
        return s.Length == 0 ? "cover" : s[..Math.Min(s.Length, 40)];
    }
}
