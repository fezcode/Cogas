using Cogas.Models;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public sealed class CoverArtTests : IDisposable
{
    static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4 };

    readonly string _root;
    readonly Db _db;
    readonly CoverArtService _covers;

    public CoverArtTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cogas-covertests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _db = new Db(Path.Combine(_root, "test.db"));
        _covers = new CoverArtService(_db, _root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    string MakeImage(string name = "art.png", byte[]? bytes = null)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes ?? PngBytes);
        return path;
    }

    /// <summary>What the database holds for a reference, or null if it holds nothing.</summary>
    byte[]? Stored(string? reference) =>
        CoverRef.TryParse(reference, out var id) ? _db.CoverImageGet(id) : null;

    string LegacyDir => Path.Combine(_root, "covers", "custom");

    [Fact]
    public void SetKeepsTheImageInTheDatabaseSoTheOriginalCanGoAway()
    {
        var source = MakeImage();
        var stored = _covers.Set("Portal 2", source);

        Assert.True(CoverRef.Is(stored));
        Assert.Equal(stored, _covers.Get("Portal 2"));

        // Deleting what the user picked must not blank the tile.
        File.Delete(source);
        Assert.Equal(PngBytes, Stored(stored));
    }

    [Fact]
    public void SetCopiesNothingToDisk()
    {
        _covers.Set("Portal 2", MakeImage());
        Assert.False(Directory.Exists(LegacyDir));
    }

    [Fact]
    public void OverrideIsSharedByEveryTitleThatNormalizesTheSame()
    {
        var stored = _covers.Set("The Witcher® 3: Wild Hunt", MakeImage());
        Assert.Equal(stored, _covers.Get("witcher 3 - wild hunt"));
    }

    [Fact]
    public void ReplacingACoverGivesANewReferenceAndDropsTheOldImage()
    {
        var two = new byte[] { 0x89, 0x50, 0x4E, 0x47, 9, 9, 9, 9 };
        var first = _covers.Set("Portal 2", MakeImage("one.png"));
        var second = _covers.Set("Portal 2", MakeImage("two.png", two));

        // A fresh reference matters: CoverCache memoizes by it, so reusing one
        // would keep serving the previous image.
        Assert.NotEqual(first, second);
        Assert.Null(Stored(first));
        Assert.Equal(two, Stored(second));
        Assert.Equal(second, _covers.Get("Portal 2"));
    }

    [Fact]
    public void ClearRemovesBothTheRecordAndTheImage()
    {
        var stored = _covers.Set("Portal 2", MakeImage());
        _covers.Clear("Portal 2");

        Assert.Null(_covers.Get("Portal 2"));
        Assert.Null(Stored(stored));
    }

    [Fact]
    public void ClearOnAGameWithNoOverrideIsHarmless()
    {
        _covers.Clear("Never Set");
        Assert.Null(_covers.Get("Never Set"));
    }

    [Fact]
    public void AllReturnsEveryOverrideKeyedByNormalizedTitle()
    {
        _covers.Set("Portal 2", MakeImage("a.png"));
        _covers.Set("Hades", MakeImage("b.png"));

        var all = _covers.All();
        Assert.Equal(2, all.Count);
        Assert.True(all.ContainsKey("portal 2"));
        Assert.True(all.ContainsKey("hades"));
    }

    [Theory]
    [InlineData("cover.png")]
    [InlineData("cover.JPG")]
    [InlineData("cover.webp")]
    public void AcceptsImageTypes(string name) => Assert.True(CoverArtService.IsSupported(name));

    [Theory]
    [InlineData("notes.txt")]
    [InlineData("game.exe")]
    [InlineData("cover.svg")]
    public void RejectsNonImageTypes(string name) => Assert.False(CoverArtService.IsSupported(name));

    [Fact]
    public void SetRejectsAnUnsupportedFile()
    {
        var txt = Path.Combine(_root, "notes.txt");
        File.WriteAllText(txt, "not an image");
        Assert.Throws<NotSupportedException>(() => _covers.Set("Portal 2", txt));
    }

    [Fact]
    public void SetRejectsAMissingFile() =>
        Assert.Throws<FileNotFoundException>(() =>
            _covers.Set("Portal 2", Path.Combine(_root, "gone.png")));

    [Fact]
    public void StoreRejectsAnEmptyFile() =>
        Assert.Throws<InvalidDataException>(() =>
            _covers.Store(MakeImage("empty.png", Array.Empty<byte>())));

    [Fact]
    public void ARejectedSetLeavesTheExistingOverrideAlone()
    {
        var stored = _covers.Set("Portal 2", MakeImage());
        Assert.ThrowsAny<Exception>(() => _covers.Set("Portal 2", Path.Combine(_root, "gone.png")));
        Assert.Equal(stored, _covers.Get("Portal 2"));
        Assert.Equal(PngBytes, Stored(stored));
    }

    // ---- custom games ----

    [Fact]
    public void RemovingACustomGameDropsItsStoredCover()
    {
        var reference = _covers.Store(MakeImage());
        _db.CustomAdd(new CustomGame { Title = "BFME II", ExePath = "game.exe", CoverPath = reference });
        var id = _db.CustomAll().Single().Id;

        _db.CustomRemove(id);

        Assert.Empty(_db.CustomAll());
        Assert.Null(Stored(reference));
    }

    // ---- migration from the file-based scheme ----

    [Fact]
    public void ACustomGamesPickedFileMovesIntoTheDatabase()
    {
        var source = MakeImage("bfme.png");
        _db.CustomAdd(new CustomGame { Title = "BFME II", ExePath = "game.exe", CoverPath = source });

        Assert.Equal(1, _covers.MigrateLegacyFiles());

        var game = _db.CustomAll().Single();
        Assert.True(CoverRef.Is(game.CoverPath));
        Assert.True(File.Exists(source)); // the user's own file is never touched

        File.Delete(source);
        Assert.Equal(PngBytes, Stored(game.CoverPath));
    }

    [Fact]
    public void ALegacyOverrideCopyMovesIntoTheDatabaseAndTheCopyGoes()
    {
        Directory.CreateDirectory(LegacyDir);
        var copy = Path.Combine(LegacyDir, "portal-2-abc.png");
        File.WriteAllBytes(copy, PngBytes);
        _db.CoverOverrideSet("portal 2", copy);

        Assert.Equal(1, _covers.MigrateLegacyFiles());

        var reference = _covers.Get("Portal 2");
        Assert.True(CoverRef.Is(reference));
        Assert.Equal(PngBytes, Stored(reference));
        Assert.False(File.Exists(copy));
        Assert.False(Directory.Exists(LegacyDir));
    }

    [Fact]
    public void MigrationLeavesAMissingFileAsItWas()
    {
        var gone = Path.Combine(_root, "gone.png");
        _db.CustomAdd(new CustomGame { Title = "BFME II", ExePath = "game.exe", CoverPath = gone });
        _db.CoverOverrideSet("portal 2", Path.Combine(LegacyDir, "also-gone.png"));

        Assert.Equal(0, _covers.MigrateLegacyFiles());

        Assert.Equal(gone, _db.CustomAll().Single().CoverPath);
        Assert.Equal(Path.Combine(LegacyDir, "also-gone.png"), _covers.Get("Portal 2"));
    }

    [Fact]
    public void MigrationSkipsWhatIsAlreadyInTheDatabaseAndUrls()
    {
        _covers.Set("Portal 2", MakeImage());
        _db.CustomAdd(new CustomGame
        {
            Title = "Web", ExePath = "game.exe", CoverPath = "https://cdn.example/art.jpg",
        });

        Assert.Equal(0, _covers.MigrateLegacyFiles());
        Assert.Equal("https://cdn.example/art.jpg", _db.CustomAll().Single().CoverPath);
    }

    [Fact]
    public void MigrationRunsOnceAndThenHasNothingToDo()
    {
        _db.CustomAdd(new CustomGame { Title = "BFME II", ExePath = "game.exe", CoverPath = MakeImage() });
        Assert.Equal(1, _covers.MigrateLegacyFiles());
        Assert.Equal(0, _covers.MigrateLegacyFiles());
        Assert.Single(_db.CustomAll());
    }
}
