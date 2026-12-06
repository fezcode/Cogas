using Avalonia.Controls;
using Cogas.Models.Guides;
using Cogas.Services.Guides;
using Cogas.Views.Guides;
using SkiaSharp;
using Xunit;

namespace Cogas.Tests.Guides;

/// <summary>A vault can be damaged, copied about, or come from someone else. None of that may hurt.</summary>
public class GuideHardeningTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-hard-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _trashed = new();

    public GuideHardeningTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    void Trash(string path)
    {
        _trashed.Add(path);
        if (Directory.Exists(path)) Directory.Delete(path, true);
        else File.Delete(path);
    }

    GuideVault NewVault() => GuideVault.Create(_root, "fezcode", Trash);

    static readonly GameId Hades = GameId.Parse("wd:Q59756366")!;

    (GuideVault Vault, VaultGuide Guide) ThreeEntries()
    {
        var vault = NewVault();
        var game = vault.EnsureGame(Hades, "Hades", Array.Empty<StoreListing>());
        var guide = vault.CreateGuide(game, "Elysium", new PlayedOn());
        foreach (var (id, title) in new[] { ("e1", "One"), ("e2", "Two"), ("e3", "Three") })
        {
            var entry = new GuideEntry { Id = id, Title = title };
            guide.Entries.Add(entry);
            vault.WriteEntry(guide, entry, "Body of " + title + ".\n");
        }
        vault.SaveGuide(guide);
        return (vault, guide);
    }

    static string PimlOf(VaultGuide guide) => Path.Combine(guide.Folder, "guide.piml");

    static VaultGuide Reread(GuideVault vault) => vault.Scan().Guides.Single();

    // ---- Markdown nobody could have written by hand ----

    [Fact]
    public void MarkdownNestedDeeperThanTheParserAllowsReadsAsPlainText()
    {
        var deep = string.Concat(Enumerable.Repeat("> ", 400)) + "the end";

        Assert.Empty(GuideMarkdown.Headings(deep));
        Assert.Empty(GuideMarkdown.Links(deep));
        var view = new MarkdownView { Markdown = deep };
        var block = Assert.IsType<TextBlock>(Assert.Single(view.Children));
        Assert.Contains("the end", string.Concat(block.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)));
    }

    // ---- files a guide may name ----

    [Fact]
    public void AnEntryNamingAFileOutsideEntriesHasNoBodyAndNeverOverwritesIt()
    {
        var (vault, guide) = ThreeEntries();
        var piml = PimlOf(guide);
        File.WriteAllText(piml, File.ReadAllText(piml).Replace("(file) " + guide.Entries[0].File, "(file) guide.piml"));

        var read = Reread(vault);
        var entry = read.Entries[0];
        Assert.Equal("", vault.ReadEntry(read, entry));

        vault.WriteEntry(read, entry, "New words.\n");
        vault.SaveGuide(read);

        Assert.StartsWith("entries/", entry.File);
        Assert.Contains("(format) 1", File.ReadAllText(piml));
        Assert.Equal("New words.\n", vault.ReadEntry(Reread(vault), Reread(vault).Entries[0]));
    }

    [Fact]
    public void DeletingAnEntryThatNamesTheGuideFileLeavesTheGuideFileAlone()
    {
        var (vault, guide) = ThreeEntries();
        var piml = PimlOf(guide);
        File.WriteAllText(piml, File.ReadAllText(piml).Replace("(file) " + guide.Entries[0].File, "(file) guide.piml"));
        var read = Reread(vault);

        vault.DeleteEntry(read, read.Entries[0]);

        Assert.True(File.Exists(piml));
        Assert.DoesNotContain(_trashed, p => p.EndsWith("guide.piml", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TwoEntriesNamingOneFileDoNotShareIt()
    {
        var (vault, guide) = ThreeEntries();
        var piml = PimlOf(guide);
        File.WriteAllText(piml, File.ReadAllText(piml).Replace("(file) " + guide.Entries[1].File, "(file) " + guide.Entries[0].File));

        var read = Reread(vault);

        Assert.Equal("Body of One.\n", vault.ReadEntry(read, read.Entries[0]));
        Assert.Equal("", vault.ReadEntry(read, read.Entries[1]));
    }

    [Fact]
    public void AMediaItemNamingAFileOutsideMediaIsNeverRecycled()
    {
        var (vault, guide) = ThreeEntries();
        var item = new MediaItem { Id = "m1", Kind = "image", Mime = "image/webp", File = "guide.piml" };
        guide.Media.Add(item);

        vault.RemoveMedia(guide, item);

        Assert.True(File.Exists(PimlOf(guide)));
        Assert.Empty(_trashed);
        Assert.Null(GuideVault.MediaPath(guide, "guide.piml"));
        Assert.Null(GuideVault.MediaPath(guide, "entries/01-one.md"));
    }

    // ---- ids ----

    [Fact]
    public void AnEntryWithNoIdNeverTakesTheIdOfOneThatHasIt()
    {
        var (vault, guide) = ThreeEntries();
        var piml = PimlOf(guide);
        var text = File.ReadAllText(piml);
        // The first entry loses its id; the second, which was e2, is the real e1 from now on.
        text = text.Replace("    (id) e1" + Environment.NewLine, "").Replace("    (id) e1\n", "").Replace("(id) e2", "(id) e1");
        Assert.DoesNotContain("(id) e2", text);
        File.WriteAllText(piml, text);

        var read = Reread(vault);

        Assert.Equal("Two", read.Find("e1")!.Title);
        Assert.Equal("Three", read.Find("e3")!.Title);
        Assert.Equal(3, read.AllEntries.Select(e => e.Id).Distinct().Count());
        Assert.Equal(new[] { "One", "Two", "Three" }, read.Entries.Select(e => e.Title));
    }

    [Fact]
    public void ACopiedGuideFolderIsListedAsDamagedNotAsASecondGuide()
    {
        var (vault, guide) = ThreeEntries();
        var copy = guide.Folder + " - Copy";
        Directory.CreateDirectory(Path.Combine(copy, "entries"));
        foreach (var file in Directory.GetFiles(guide.Folder, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(copy, Path.GetRelativePath(guide.Folder, file)));

        var snapshot = vault.Scan();

        Assert.Single(snapshot.Guides);
        var damaged = Assert.Single(snapshot.Games.Single().Damaged);
        Assert.Contains("same id", damaged.Message);
    }

    // ---- the Recycle Bin ----

    [Fact]
    public void ADeleteTheShellCancelledIsReportedAsAFileError()
    {
        var ex = Assert.Throws<IOException>(() =>
            GuideFiles.RecycleWith(_root, _ => throw new OperationCanceledException()));
        Assert.Contains("not removed", ex.Message);
    }

    // ---- pictures on the way to the screen ----

    static void WritePng(string path, int w, int h)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bmp = new SKBitmap(w, h);
        using var image = SKImage.FromBitmap(bmp);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    [Fact]
    public void APictureFarLargerThanAGuideEverHoldsIsNotOfferedForDecoding()
    {
        var huge = Path.Combine(_root, "media", "huge.png");
        var small = Path.Combine(_root, "media", "small.png");
        WritePng(huge, 12000, 40);
        WritePng(small, 40, 30);
        File.WriteAllText(Path.Combine(_root, "media", "junk.png"), "not a picture");

        Assert.False(GuideImages.Showable(huge));
        Assert.True(GuideImages.Showable(small));
        Assert.False(GuideImages.Showable(Path.Combine(_root, "media", "junk.png")));
        Assert.False(GuideImages.Showable(Path.Combine(_root, "media", "missing.png")));
    }

    [Fact]
    public void OnlyFilesInTheMediaFolderCountAsPictures()
    {
        Assert.NotNull(GuideVault.MediaPath(_root, "media/a.png"));
        Assert.Null(GuideVault.MediaPath(_root, "elsewhere.png"));
        Assert.Null(GuideVault.MediaPath(_root, "media/../guide.piml"));
        Assert.Null(GuideVault.MediaPath(_root, "entries/01-one.md"));
    }
}
