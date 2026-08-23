using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public sealed class CoverArtTests : IDisposable
{
    readonly string _root;
    readonly CoverArtService _covers;

    public CoverArtTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cogas-covertests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _covers = new CoverArtService(new Db(Path.Combine(_root, "test.db")), _root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    string MakeImage(string name = "art.png")
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4 });
        return path;
    }

    [Fact]
    public void SetCopiesTheImageInSoTheOriginalCanGoAway()
    {
        var source = MakeImage();
        var stored = _covers.Set("Portal 2", source);

        Assert.True(File.Exists(stored));
        Assert.NotEqual(source, stored);

        // Deleting what the user picked must not blank the tile.
        File.Delete(source);
        Assert.True(File.Exists(stored));
        Assert.Equal(stored, _covers.Get("Portal 2"));
    }

    [Fact]
    public void OverrideIsSharedByEveryTitleThatNormalizesTheSame()
    {
        var stored = _covers.Set("The Witcher® 3: Wild Hunt", MakeImage());
        Assert.Equal(stored, _covers.Get("witcher 3 - wild hunt"));
    }

    [Fact]
    public void ReplacingACoverGivesANewPathAndDropsTheOldFile()
    {
        var first = _covers.Set("Portal 2", MakeImage("one.png"));
        var second = _covers.Set("Portal 2", MakeImage("two.png"));

        // A fresh name matters: CoverCache memoizes by path, so reusing one would
        // keep serving the previous image.
        Assert.NotEqual(first, second);
        Assert.False(File.Exists(first));
        Assert.True(File.Exists(second));
        Assert.Equal(second, _covers.Get("Portal 2"));
    }

    [Fact]
    public void ClearRemovesBothTheRecordAndTheCopy()
    {
        var stored = _covers.Set("Portal 2", MakeImage());
        _covers.Clear("Portal 2");

        Assert.Null(_covers.Get("Portal 2"));
        Assert.False(File.Exists(stored));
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
}
