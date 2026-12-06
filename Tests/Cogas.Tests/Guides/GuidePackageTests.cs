using System.IO.Compression;
using System.Text;
using Cogas.Models.Guides;
using Cogas.Services.Guides;
using SkiaSharp;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuidePackageTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-pack-" + Guid.NewGuid().ToString("N"));
    const string Account = "u_abcdefghijkl";
    static readonly GameId Hades = GameId.Parse("wd:Q59756366")!;

    public GuidePackageTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    static void Trash(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, true);
        else File.Delete(path);
    }

    static byte[] Png(int w = 640, int h = 360)
    {
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.DarkSlateBlue);
            using var paint = new SKPaint { Color = SKColors.Orange };
            canvas.DrawCircle(w / 2f, h / 2f, h / 3f, paint);
        }
        using var image = SKImage.FromBitmap(bmp);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    (GuideVault Vault, VaultGuide Guide) Sample(GameId? game = null)
    {
        var vault = GuideVault.Create(_root, "fezcode", Trash);
        var g = vault.EnsureGame(game ?? Hades, "Hades", new[] { new StoreListing("steam", "1145360", "Hades") });
        var guide = vault.CreateGuide(g, "Getting through Elysium", new PlayedOn("steam", "1145360"));
        guide.Game = g;
        var picture = vault.AddMedia(guide, GuideImages.Process(Png(), GuideProfile.V1, GuideImageFormat.Webp), "The arena", "paste");
        var bosses = new GuideEntry { Id = "e1", Title = "The twin bosses" };
        var corner = new GuideEntry { Id = "e2", Title = "The safe corner" };
        bosses.Children.Add(corner);
        guide.Entries.Clear();
        guide.Entries.Add(bosses);
        guide.Entries.Add(new GuideEntry { Id = "e3", Title = "A heading with no text" });
        vault.WriteEntry(guide, bosses, $"Both at once.\n\n![The arena]({picture.File})\n");
        vault.WriteEntry(guide, corner, "Hug the pillar. See [the bosses](guide:e1).\n");
        vault.SaveGuide(guide);
        return (vault, guide);
    }

    static List<string> Messages(VaultGuide guide) =>
        GuidePackage.Check(guide, GuideProfile.V1, Account).Select(p => p.Message).ToList();

    [Fact]
    public void AGuideThatIsInOrderHasNothingAgainstIt()
    {
        var (_, guide) = Sample();
        Assert.Empty(Messages(guide));
    }

    [Fact]
    public void ThePackageHoldsTheTwoFilesTheNamedEntriesAndTheListedPicturesAsTheyAreOnDisk()
    {
        var (_, guide) = Sample();
        File.WriteAllText(Path.Combine(guide.Folder, "entries", "99-not-in-the-outline.md"), "a draft");
        File.WriteAllText(Path.Combine(guide.Folder, "notes.txt"), "mine");

        var zip = GuidePackage.Build(guide);

        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        var names = archive.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal).ToList();
        var expected = new[] { "guide.piml", "game.piml", guide.Entries[0].File!, guide.Entries[0].Children[0].File!, guide.Media[0].File }
            .OrderBy(n => n, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, names);

        byte[] Read(string name)
        {
            using var s = archive.GetEntry(name)!.Open();
            using var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }
        Assert.Equal(File.ReadAllBytes(Path.Combine(guide.Folder, "guide.piml")), Read("guide.piml"));
        Assert.Equal(File.ReadAllBytes(Path.Combine(guide.Game!.Folder, "game.piml")), Read("game.piml"));
        Assert.Equal(File.ReadAllBytes(Path.Combine(guide.Folder, "media", Path.GetFileName(guide.Media[0].File))), Read(guide.Media[0].File));
    }

    [Fact]
    public void ThePackageIsAPlainZip()
    {
        var (_, guide) = Sample();
        var zip = GuidePackage.Build(guide);

        // No zip64 end-of-central-directory record or locator, and no zip64 extra field (id 0x0001).
        Assert.Equal(-1, IndexOf(zip, new byte[] { 0x50, 0x4B, 0x06, 0x06 }));
        Assert.Equal(-1, IndexOf(zip, new byte[] { 0x50, 0x4B, 0x06, 0x07 }));
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        Assert.All(archive.Entries, e => Assert.DoesNotContain('\\', e.FullName));
        Assert.All(archive.Entries, e => Assert.False(e.FullName.EndsWith('/')));
    }

    static int IndexOf(byte[] hay, byte[] needle)
    {
        for (var i = 0; i + needle.Length <= hay.Length; i++)
            if (hay.AsSpan(i, needle.Length).SequenceEqual(needle)) return i;
        return -1;
    }

    [Fact]
    public void AGameWithoutAWikidataIdCannotBePublished()
    {
        var (_, guide) = Sample(GameId.NewLocal());
        Assert.Contains(Messages(guide), m => m.Contains("Wikidata"));
    }

    [Fact]
    public void AGuideThatBelongsToAnotherAccountCannotBePublishedFromThisOne()
    {
        var (vault, guide) = Sample();
        guide.Author = guide.Author with { Id = "u_someoneelse1" };
        vault.SaveGuide(guide);
        Assert.Contains(Messages(guide), m => m.Contains("another account"));

        guide.Author = guide.Author with { Id = Account };
        Assert.Empty(Messages(guide));
    }

    [Fact]
    public void APictureInTheTextThatTheGuideDoesNotListIsNamedWithItsEntry()
    {
        var (vault, guide) = Sample();
        vault.WriteEntry(guide, guide.Entries[0], "![gone](media/nothere.webp) and ![far](https://example.com/a.png)\n");

        var problem = Assert.Single(GuidePackage.Check(guide, GuideProfile.V1, Account));
        Assert.Contains("media/nothere.webp", problem.Message);
        Assert.Equal("e1", problem.EntryId);
    }

    [Fact]
    public void APictureFileThatWasChangedOrRemovedByHandIsRefused()
    {
        var (_, guide) = Sample();
        var file = Path.Combine(guide.Folder, "media", Path.GetFileName(guide.Media[0].File));
        File.WriteAllBytes(file, File.ReadAllBytes(file).Concat(new byte[] { 0 }).ToArray());
        Assert.Contains(Messages(guide), m => m.Contains("changed"));

        File.Delete(file);
        Assert.Contains(Messages(guide), m => m.Contains("missing"));
    }

    [Fact]
    public void AnEntryOverTheSizeLimitIsRefused()
    {
        var (vault, guide) = Sample();
        vault.WriteEntry(guide, guide.Entries[0].Children[0], new string('a', GuidePackage.MaxEntryBytes + 1));
        var problem = Assert.Single(GuidePackage.Check(guide, GuideProfile.V1, Account));
        Assert.Contains("256 KB", problem.Message);
        Assert.Equal("e2", problem.EntryId);
    }

    [Fact]
    public void TooManyEntriesTooDeepOrAnOddIdAreRefused()
    {
        var (_, guide) = Sample();
        var small = GuideProfile.V1 with { MaxEntries = 2, MaxDepth = 1 };
        var messages = GuidePackage.Check(guide, small, Account).Select(p => p.Message).ToList();
        Assert.Contains(messages, m => m.Contains("at most 2 entries"));
        Assert.Contains(messages, m => m.Contains("deep"));

        guide.Entries[1].Id = "Not An Id";
        Assert.Contains(Messages(guide), m => m.Contains("Not An Id"));
    }

    [Fact]
    public void ASummarySaysWhatWillBeSent()
    {
        var (_, guide) = Sample();
        var summary = GuidePackage.Summarize(guide);
        Assert.Equal(3, summary.Entries);
        Assert.Equal(1, summary.Pictures);
        Assert.True(summary.Bytes > guide.Media[0].Bytes);
    }

    [Fact]
    public void UnpackingWritesTheSameFilesIntoAnEmptyFolder()
    {
        var (_, guide) = Sample();
        var zip = GuidePackage.Build(guide);
        var into = Path.Combine(_root, "unpacked");

        GuidePackage.Unpack(zip, into);

        Assert.Equal(File.ReadAllBytes(Path.Combine(guide.Folder, "guide.piml")), File.ReadAllBytes(Path.Combine(into, "guide.piml")));
        Assert.True(File.Exists(Path.Combine(into, guide.Media[0].File.Replace('/', Path.DirectorySeparatorChar))));
        Assert.True(File.Exists(Path.Combine(into, "game.piml")));
    }

    [Theory]
    [InlineData("../evil.md")]
    [InlineData("entries/../../evil.md")]
    [InlineData("/abs.md")]
    [InlineData("C:/abs.md")]
    [InlineData("readme.txt")]
    [InlineData("entries\\back.md")]
    public void UnpackingRefusesAnythingOutsideThePackageShape(string name)
    {
        var into = Path.Combine(_root, "unpacked");
        Assert.Throws<InvalidDataException>(() => GuidePackage.Unpack(ZipOf(("guide.piml", "x"), ("game.piml", "x"), (name, "x")), into));
        Assert.False(Directory.Exists(into));
        Assert.False(File.Exists(Path.Combine(_root, "evil.md")));
    }

    [Fact]
    public void UnpackingRefusesAPackageWithoutItsTwoFilesOrWithANameTwice()
    {
        var into = Path.Combine(_root, "unpacked");
        Assert.Throws<InvalidDataException>(() => GuidePackage.Unpack(ZipOf(("guide.piml", "x")), into));
        Assert.Throws<InvalidDataException>(() => GuidePackage.Unpack(
            ZipOf(("guide.piml", "x"), ("game.piml", "x"), ("entries/a.md", "1"), ("entries/A.md", "2")), into));
        Assert.Throws<InvalidDataException>(() => GuidePackage.Unpack(Encoding.ASCII.GetBytes("not a zip at all"), into));
    }

    [Fact]
    public void TheSitesRevisionTakesTheGuidesPlaceAndTheOldFilesGoToTheBin()
    {
        var (vault, guide) = Sample();
        var package = GuidePackage.Build(guide); // what the site holds
        var trashed = new List<string>();
        var mine = GuideVault.Open(vault.Root, p => { trashed.Add(p); Trash(p); });
        guide = mine.Scan().Guides.Single();
        mine.WriteEntry(guide, guide.Entries[0], "a local edit that was never published\n");
        var folder = guide.Folder;
        var origin = new GuideOrigin("https://cogas.fezcode.studio", "https://cogas.fezcode.studio/g/x", 4, new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc));

        var fresh = mine.ReplaceGuide(guide, package, origin);

        Assert.Equal(folder, fresh.Folder);
        Assert.Equal(guide.Id, fresh.Id);
        Assert.StartsWith("Both at once.", mine.ReadEntry(fresh, fresh.Entries[0]));
        Assert.Equal(origin, mine.Scan().Guides.Single().Origin);
        Assert.Contains(folder, trashed);
        Assert.False(File.Exists(Path.Combine(folder, "game.piml")));
        Assert.Single(Directory.GetDirectories(Path.GetDirectoryName(folder)!));
    }

    [Fact]
    public void APackageForAnotherGuideNeverReplacesThisOne()
    {
        var (vault, guide) = Sample();
        var other = vault.CreateGuide(guide.Game!, "Another guide", new PlayedOn());
        other.Game = guide.Game;
        var package = GuidePackage.Build(other);
        var origin = new GuideOrigin("https://cogas.fezcode.studio", "u", 2, DateTime.UtcNow);

        Assert.Throws<InvalidDataException>(() => vault.ReplaceGuide(guide, package, origin));

        Assert.StartsWith("Both at once.", vault.ReadEntry(guide, guide.Entries[0]));
        Assert.Equal(2, Directory.GetDirectories(Path.GetDirectoryName(guide.Folder)!).Length);
    }

    [Fact]
    public void FolderEntriesInAPackageArePassedOver()
    {
        var into = Path.Combine(_root, "unpacked");
        GuidePackage.Unpack(ZipOf(("entries/", ""), ("media/", ""), ("media/shots/", ""), ("guide.piml", "g"), ("game.piml", "x"), ("entries/a.md", "1")), into);
        Assert.Equal("1", File.ReadAllText(Path.Combine(into, "entries", "a.md")));
        Assert.Throws<InvalidDataException>(() => GuidePackage.Unpack(ZipOf(("guide.piml", "g"), ("game.piml", "x"), ("other/", "")), into + "2"));
    }

    [Fact]
    public void ARefusedPackageLeavesNothingBesideTheTarget()
    {
        var into = Path.Combine(_root, "unpacked");
        Assert.Throws<InvalidDataException>(() => GuidePackage.Unpack(ZipOf(("guide.piml", "x"), ("game.piml", "x"), ("../evil.md", "x")), into));
        Assert.Empty(Directory.GetFileSystemEntries(_root, "unpacked*"));
    }

    [Fact]
    public void WhileTheSitesRevisionIsUnpackedNoSecondGuideAppearsInTheVault()
    {
        var (vault, guide) = Sample();
        var package = GuidePackage.Build(guide);
        var guides = Path.GetDirectoryName(guide.Folder)!;
        var seen = new List<int>();
        var watching = GuideVault.Open(vault.Root, p => { seen.Add(Directory.GetDirectories(guides).Length); Trash(p); });
        guide = watching.Scan().Guides.Single();

        watching.ReplaceGuide(guide, package, new GuideOrigin("https://cogas.fezcode.studio", "u", 1, DateTime.UtcNow));

        Assert.Equal(new[] { 1 }, seen); // at the moment the old copy is binned, it is still the only folder among the guides
        Assert.Single(Directory.GetDirectories(guides));
        Assert.DoesNotContain(Directory.GetDirectories(guide.Game!.Folder), d => Path.GetFileName(d).StartsWith('.'));
    }

    static byte[] ZipOf(params (string Name, string Text)[] files)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in files)
            {
                using var s = archive.CreateEntry(name).Open();
                s.Write(Encoding.UTF8.GetBytes(text));
            }
        return stream.ToArray();
    }
}
