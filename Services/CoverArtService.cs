using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// User-chosen cover art, which wins over whatever a store provided.
///
/// The picked image is read once and its bytes kept in the database, so moving or
/// deleting the original does not blank the tile later, and a copy of cogas.db
/// carries every custom cover with it. Each stored image gets a fresh id, and that
/// id is what the handed-out <see cref="CoverRef"/> names — which matters because
/// <see cref="CoverCache"/> memoizes by reference, so a replaced cover never keeps
/// serving the previous image.
///
/// Overrides are keyed by normalized title, matching how the library merges a game
/// across stores, so one chosen image covers every copy of that game.
/// </summary>
public sealed class CoverArtService
{
    static readonly string[] AllowedExtensions = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };

    /// <summary>Anything larger is a wallpaper, not a cover, and would only bloat the database.</summary>
    public const int MaxBytes = 24 * 1024 * 1024;

    readonly Db _db;
    readonly string _legacyDir;

    public CoverArtService(Db db, string dataDir)
    {
        _db = db;
        // Releases before 0.14 copied picked files here and recorded only the path.
        _legacyDir = Path.Combine(dataDir, "covers", "custom");
    }

    public Dictionary<string, string> All() => _db.CoverOverridesAll();

    public string? Get(string title) => _db.CoverOverrideGet(TitleNormalizer.Normalize(title));

    public static bool IsSupported(string path) =>
        AllowedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Reads an image file into the database and returns the reference to put in a
    /// cover field. The file itself is left exactly where it was.
    /// </summary>
    public string Store(string sourcePath)
    {
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("That image no longer exists.", sourcePath);
        if (!IsSupported(sourcePath))
            throw new NotSupportedException(
                $"{Path.GetExtension(sourcePath)} is not a supported image type. Use PNG, JPG, WEBP, BMP or GIF.");

        var bytes = File.ReadAllBytes(sourcePath);
        if (bytes.Length == 0)
            throw new InvalidDataException("That image file is empty.");
        if (bytes.Length > MaxBytes)
            throw new InvalidDataException(
                $"That image is {bytes.Length / 1048576.0:0.0} MB; cover art is capped at {MaxBytes / 1048576} MB.");

        var ext = Path.GetExtension(sourcePath).ToLowerInvariant();
        return CoverRef.Make(_db.CoverImageAdd(ext, bytes));
    }

    /// <summary>Stores the image and makes it the override for the title. Returns the reference.</summary>
    public string Set(string title, string sourcePath)
    {
        var key = TitleNormalizer.Normalize(title);
        var stored = Store(sourcePath);
        var previous = _db.CoverOverrideGet(key);
        _db.CoverOverrideSet(key, stored);
        Discard(previous);
        return stored;
    }

    /// <summary>Drops the override and its stored image, restoring the store's art.</summary>
    public void Clear(string title)
    {
        var key = TitleNormalizer.Normalize(title);
        var previous = _db.CoverOverrideGet(key);
        _db.CoverOverrideRemove(key);
        Discard(previous);
    }

    /// <summary>
    /// Releases before 0.14 kept custom covers as files: an override was a copy under
    /// covers\custom, and a custom game's cover was just the path the user picked —
    /// never copied at all, so it vanished with the original. This moves whatever is
    /// still on disk into the database. A file that has already gone is left as it
    /// is rather than dropped: a drive that is merely unplugged today may be back
    /// tomorrow. Runs once per start and is cheap when there is nothing to move.
    /// </summary>
    public int MigrateLegacyFiles()
    {
        var moved = 0;

        foreach (var (key, cover) in _db.CoverOverridesAll())
        {
            if (CoverRef.Is(cover) || !TryStore(cover, out var stored)) continue;
            _db.CoverOverrideSet(key, stored);
            Discard(cover); // our own copy, no longer needed
            moved++;
        }

        foreach (var game in _db.CustomAll())
        {
            var cover = game.CoverPath;
            if (cover == null || CoverRef.Is(cover) || cover.Contains("://")) continue;
            if (!TryStore(cover, out var stored)) continue;
            _db.CustomSetCover(game.Id, stored); // the original is the user's file: untouched
            moved++;
        }

        try
        {
            if (Directory.Exists(_legacyDir) && !Directory.EnumerateFileSystemEntries(_legacyDir).Any())
                Directory.Delete(_legacyDir);
        }
        catch { /* leaving an empty folder behind is fine */ }

        return moved;
    }

    bool TryStore(string sourcePath, out string stored)
    {
        try
        {
            stored = Store(sourcePath);
            return true;
        }
        catch
        {
            // Missing, locked, oversized or not an image: leave the record alone.
            stored = "";
            return false;
        }
    }

    /// <summary>Drops a cover this service owns: a stored image, or a copy an older release made.</summary>
    void Discard(string? cover)
    {
        if (cover == null) return;
        if (CoverRef.TryParse(cover, out var imageId))
        {
            _db.CoverImageRemove(imageId);
            return;
        }
        // Only ever delete our own copies, never a file the user pointed at.
        if (!cover.StartsWith(_legacyDir, StringComparison.OrdinalIgnoreCase)) return;
        try { File.Delete(cover); } catch { /* a locked file is not worth failing over */ }
    }
}
