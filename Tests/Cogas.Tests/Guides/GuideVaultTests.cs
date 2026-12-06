using Cogas.Models.Guides;
using Cogas.Services.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuideVaultTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "cogas-vault-" + Guid.NewGuid().ToString("N"));
    readonly List<string> _trashed = new();

    public GuideVaultTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    GuideVault NewVault() => GuideVault.Create(_root, "fezcode", Trash);

    void Trash(string path)
    {
        _trashed.Add(path);
        if (Directory.Exists(path)) Directory.Delete(path, true);
        else File.Delete(path);
    }

    static readonly GameId Hades = GameId.Parse("wd:Q63952880")!;

    static StoreListing[] HadesStores => new[] { new StoreListing("steam", "1145360", "Hades") };

    [Fact]
    public void CreateMakesAMarkedVaultFolder()
    {
        var vault = NewVault();
        Assert.Equal(Path.Combine(_root, "CogasGuidesVault"), vault.Root);
        var text = File.ReadAllText(Path.Combine(vault.Root, "vault.piml"));
        Assert.Contains("(format) 1", text);
        Assert.Contains("(name) fezcode", text);
        Assert.True(Directory.Exists(Path.Combine(vault.Root, "games")));
        Assert.Equal("fezcode", vault.Author.Name);
    }

    [Fact]
    public void CreateOverAnExistingVaultOpensItInstead()
    {
        NewVault();
        var again = GuideVault.Create(_root, "someone else", Trash);
        Assert.Equal("fezcode", again.Author.Name);
    }

    [Fact]
    public void OpenSaysWhyAFolderIsNotAVault()
    {
        Assert.Equal(VaultProblem.Missing,
            Assert.Throws<VaultException>(() => GuideVault.Open(Path.Combine(_root, "nope"))).Problem);
        Assert.Equal(VaultProblem.NotAVault,
            Assert.Throws<VaultException>(() => GuideVault.Open(_root)).Problem);

        var newer = Path.Combine(_root, "newer");
        Directory.CreateDirectory(newer);
        File.WriteAllText(Path.Combine(newer, "vault.piml"), "(format) 2\n(created) 2026-12-06T18:20:00Z\n(author)\n  (name) x\n");
        Assert.Equal(VaultProblem.NewerFormat,
            Assert.Throws<VaultException>(() => GuideVault.Open(newer)).Problem);

        var broken = Path.Combine(_root, "broken");
        Directory.CreateDirectory(broken);
        File.WriteAllText(Path.Combine(broken, "vault.piml"), "(format\n");
        Assert.Equal(VaultProblem.Unreadable,
            Assert.Throws<VaultException>(() => GuideVault.Open(broken)).Problem);
    }

    VaultGuide WriteSample(GuideVault vault)
    {
        var game = vault.EnsureGame(Hades, "Hades", HadesStores);
        var guide = vault.CreateGuide(game, "Getting through Elysium",
            new PlayedOn("steam", "1145360", "Hades", "1.38290"));
        guide.Summary = "Where I kept dying and what finally worked.";
        var bosses = new GuideEntry { Id = "e1", Title = "The twin bosses", Tags = { "boss", "Elysium" } };
        var corner = new GuideEntry { Id = "e3", Title = "The safe corner" };
        bosses.Children.Add(corner);
        var build = new GuideEntry { Id = "e2", Title = "Build that worked", Spoiler = true };
        guide.Entries.Add(bosses);
        guide.Entries.Add(build);
        vault.WriteEntry(guide, bosses, "Stay in the lower-left corner.\n");
        vault.WriteEntry(guide, corner, "## Positioning\n\nHug the pillar.\n");
        vault.WriteEntry(guide, build, "Shield, with [the corner](guide:e3).\n");
        vault.SaveGuide(guide);
        return guide;
    }

    [Fact]
    public void AGuideReadsBackAsItWasWritten()
    {
        var vault = NewVault();
        var written = WriteSample(vault);

        var game = Assert.Single(GuideVault.Open(vault.Root, Trash).Scan().Games);
        Assert.Equal(Hades, game.Id);
        Assert.Equal("Hades", game.Title);
        Assert.Equal(HadesStores, game.Stores);
        Assert.Equal("hades-Q63952880", Path.GetFileName(game.Folder));

        var guide = Assert.Single(game.Guides);
        Assert.Same(game, guide.Game);
        Assert.Equal(written.Id, guide.Id);
        Assert.Equal("Getting through Elysium", guide.Title);
        Assert.Equal("Where I kept dying and what finally worked.", guide.Summary);
        Assert.Equal("en", guide.Language);
        Assert.Equal("fezcode", guide.Author.Name);
        Assert.Equal(1, guide.Revision);
        Assert.Equal(new PlayedOn("steam", "1145360", "Hades", "1.38290"), guide.PlayedOn);
        Assert.Equal(written.Created, guide.Created);
        Assert.Equal(DateTimeKind.Utc, guide.Created.Kind);

        Assert.Equal(new[] { "e1", "e2" }, guide.Entries.Select(e => e.Id));
        var bosses = guide.Entries[0];
        Assert.Equal("The twin bosses", bosses.Title);
        Assert.Equal("entries/01-the-twin-bosses.md", bosses.File);
        Assert.Equal(new[] { "boss", "Elysium" }, bosses.Tags);
        Assert.False(bosses.Spoiler);
        Assert.Equal("e3", Assert.Single(bosses.Children).Id);
        Assert.True(guide.Entries[1].Spoiler);
        Assert.Equal("Stay in the lower-left corner.\n", vault.ReadEntry(guide, bosses));
        Assert.Empty(guide.Media);
    }

    [Fact]
    public void AnUnquotedVersionNumberKeepsItsTrailingZero()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        var path = Path.Combine(guide.Folder, "guide.piml");
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"1.38290\"", "1.38290"));
        Assert.Contains("(game version) 1.38290", File.ReadAllText(path));

        Assert.Equal("1.38290", vault.Scan().Guides.Single().PlayedOn.GameVersion);
    }

    [Fact]
    public void WhatCogasDoesNotKnowSurvivesASave()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        var path = Path.Combine(guide.Folder, "guide.piml");
        var text = File.ReadAllText(path)
            .Replace("(title) Getting through Elysium", "# my own note\n(title) Getting through Elysium\n(mood) stubborn")
            .Replace("    (title) The twin bosses", "    (title) The twin bosses\n    (difficulty) 9");
        File.WriteAllText(path, text);

        var loaded = vault.Scan().Guides.Single();
        loaded.Title = "Elysium, finally";
        vault.SaveGuide(loaded, touch: false);

        var after = File.ReadAllText(path);
        Assert.Equal(text.Replace("(title) Getting through Elysium", "(title) Elysium, finally"), after);

        loaded.Entries[0].Title = "Theseus and Asterius";
        vault.SaveGuide(loaded, touch: false);
        after = File.ReadAllText(path);
        Assert.Contains("# my own note", after);
        Assert.Contains("(mood) stubborn", after);
        Assert.Contains("(difficulty) 9", after);
        Assert.Contains("(title) Theseus and Asterius", after);
    }

    [Fact]
    public void ADamagedGuideDoesNotHideTheOthers()
    {
        var vault = NewVault();
        var good = WriteSample(vault);
        var bad = vault.CreateGuide(good.Game!, "Fishing spots", new PlayedOn());
        File.WriteAllText(Path.Combine(bad.Folder, "guide.piml"), "(format) 1\n(title\n");

        var game = vault.Scan().Games.Single();
        Assert.Equal("Getting through Elysium", Assert.Single(game.Guides).Title);
        var damaged = Assert.Single(game.Damaged);
        Assert.Equal(bad.Folder, damaged.Folder);
        Assert.Equal("guide.piml", damaged.File);
        Assert.Equal(2, damaged.Line);
        Assert.NotEqual("", damaged.Message);
    }

    [Fact]
    public void AGuideWithoutAnIdIsDamagedNotInvented()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        var path = Path.Combine(guide.Folder, "guide.piml");
        File.WriteAllText(path, string.Join("\n", File.ReadAllLines(path).Where(l => !l.StartsWith("(id)"))));
        var game = vault.Scan().Games.Single();
        Assert.Empty(game.Guides);
        Assert.Single(game.Damaged);
    }

    [Fact]
    public void AnEntryIdUsedTwiceIsMadeUniqueOnRead()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        var path = Path.Combine(guide.Folder, "guide.piml");
        File.WriteAllText(path, File.ReadAllText(path).Replace("(id) e2", "(id) e1"));
        var ids = vault.Scan().Guides.Single().AllEntries.Select(e => e.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(3, ids.Count);
    }

    [Fact]
    public void AMissingEntryFileReadsAsEmpty()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        File.Delete(Path.Combine(guide.Folder, "entries", "01-the-twin-bosses.md"));
        Assert.Equal("", vault.ReadEntry(guide, guide.Entries[0]));
    }

    [Fact]
    public void AnEntryFilePathCannotLeaveTheGuideFolder()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        File.WriteAllText(Path.Combine(_root, "secret.md"), "no");
        guide.Entries[0].File = "../../../../../secret.md";
        Assert.Equal("", vault.ReadEntry(guide, guide.Entries[0]));
    }

    [Fact]
    public void TwoGuidesWithOneTitleGetDistinctFolders()
    {
        var vault = NewVault();
        var game = vault.EnsureGame(Hades, "Hades", HadesStores);
        var a = vault.CreateGuide(game, "Notes", new PlayedOn());
        var b = vault.CreateGuide(game, "Notes", new PlayedOn());
        Assert.NotEqual(a.Folder, b.Folder);
        Assert.Equal(2, vault.Scan().Games.Single().Guides.Count);
    }

    [Fact]
    public void ALongOrSymbolOnlyTitleStillMakesAShortFolder()
    {
        var vault = NewVault();
        var game = vault.EnsureGame(Hades, "Hades", HadesStores);
        var longOne = vault.CreateGuide(game, new string('x', 300), new PlayedOn());
        var symbols = vault.CreateGuide(game, "?!*:<>|", new PlayedOn());
        Assert.True(Path.GetFileName(longOne.Folder).Length <= 48 + 9);
        Assert.StartsWith("untitled-", Path.GetFileName(symbols.Folder));
        Assert.Equal("?!*:<>|", vault.Scan().Guides.Single(g => g.Id == symbols.Id).Title);
    }

    [Fact]
    public void EnsureGameFindsTheExistingFolderAndJoinsItsStores()
    {
        var vault = NewVault();
        var first = vault.EnsureGame(Hades, "Hades", HadesStores);
        var second = vault.EnsureGame(Hades, "HADES", new[] { new StoreListing("epic", "min", "Hades") });
        Assert.Equal(first.Folder, second.Folder);
        var game = vault.Scan().Games.Single();
        Assert.Equal("Hades", game.Title);
        Assert.Equal(new[] { "steam:1145360", "epic:min" }, game.Stores.Select(s => s.Key));
    }

    [Fact]
    public void DeletingAGuideSendsItsFolderToTheBin()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        vault.DeleteGuide(guide);
        Assert.Equal(new[] { guide.Folder }, _trashed);
        Assert.Empty(vault.Scan().Games.Single().Guides);
    }

    [Fact]
    public void DeletingAnEntryBinsItsFileAndItsChildren()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        vault.DeleteEntry(guide, guide.Entries[0]);
        Assert.Equal(2, _trashed.Count);
        var loaded = vault.Scan().Guides.Single();
        Assert.Equal(new[] { "e2" }, loaded.AllEntries.Select(e => e.Id));
    }

    static ProcessedImage Picture(byte seed = 1)
    {
        var bytes = new byte[] { seed, 2, 3, 4 };
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
        return new ProcessedImage(bytes, "image/webp", ".webp", 1280, 720, hash);
    }

    [Fact]
    public void SavingAGuideWhoseFolderIsGoneDoesNotBringItBack()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        Directory.Delete(guide.Folder, true);

        Assert.ThrowsAny<IOException>(() => vault.WriteEntry(guide, guide.Entries[0], "typed after the delete"));
        Assert.ThrowsAny<IOException>(() => vault.SaveGuide(guide));
        Assert.ThrowsAny<IOException>(() => vault.AddMedia(guide, Picture(), null, "paste"));
        Assert.False(Directory.Exists(guide.Folder));
    }

    [Theory]
    [InlineData("-0")]
    [InlineData("-0.0")]
    [InlineData("007")]
    public void ATitleThatLooksLikeANumberStaysAsWritten(string title)
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        guide.Title = title;
        vault.SaveGuide(guide);

        Assert.Equal(title, vault.Scan().Guides.Single().Title);
    }

    [Fact]
    public void WhereAGuideWasPublishedIsKeptInItsFile()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        var when = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
        guide.Origin = new GuideOrigin("https://cogas.fezcode.studio", "https://cogas.fezcode.studio/g/abc", 1, when);
        vault.SaveGuide(guide, touch: false);

        var text = File.ReadAllText(Path.Combine(guide.Folder, "guide.piml"));
        Assert.Contains("(origin)", text);
        Assert.Contains("(published revision) 1", text);
        Assert.Equal(guide.Origin, vault.Scan().Guides.Single().Origin);

        guide.Origin = guide.Origin with { Unpublished = true };
        vault.SaveGuide(guide, touch: false);
        Assert.True(vault.Scan().Guides.Single().Origin!.Unpublished);

        guide.Origin = null;
        vault.SaveGuide(guide, touch: false);
        Assert.Null(vault.Scan().Guides.Single().Origin);
    }

    [Fact]
    public void TheFirstEditAfterPublishingMovesToTheNextRevisionAndLaterEditsStayThere()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        vault.SaveGuide(guide);
        Assert.Equal(1, guide.Revision); // never published: stays at 1 however often it is saved

        guide.Origin = new GuideOrigin("https://cogas.fezcode.studio", "https://cogas.fezcode.studio/g/abc", 1, DateTime.UtcNow);
        vault.SaveGuide(guide, touch: false);
        Assert.Equal(1, guide.Revision); // recording the publish is not an edit
        Assert.False(guide.HasUnpublishedChanges);

        guide.Title = "Getting through Elysium, again";
        vault.SaveGuide(guide);
        vault.SaveGuide(guide);
        Assert.Equal(2, guide.Revision);
        Assert.True(guide.HasUnpublishedChanges);
        Assert.Equal(2, vault.Scan().Guides.Single().Revision);
    }

    [Fact]
    public void TheSamePictureAddedTwiceIsStoredOnce()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        var first = vault.AddMedia(guide, Picture(), "arena", "clipboard");
        var second = vault.AddMedia(guide, Picture(), "again", "file");
        Assert.Equal(first.Id, second.Id);
        Assert.Equal("media/" + Picture().FileName, first.File);

        var media = Assert.Single(vault.Scan().Guides.Single().Media);
        Assert.Equal("image", media.Kind);
        Assert.Equal("image/webp", media.Mime);
        Assert.Equal(1280, media.Width);
        Assert.Equal(720, media.Height);
        Assert.Equal(4, media.Bytes);
        Assert.Equal(Picture().Sha256, media.Sha256);
        Assert.Equal("arena", media.Alt);
        Assert.Equal("clipboard", media.Source);
        Assert.Single(Directory.GetFiles(Path.Combine(guide.Folder, "media")));
    }

    [Fact]
    public void MediaCogasCannotShowIsKeptAsWritten()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        var path = Path.Combine(guide.Folder, "guide.piml");
        File.WriteAllText(path, File.ReadAllText(path).Replace("(media) nil",
            "(media)\n  > (item)\n    (id) v1\n    (kind) video\n    (file) media/clip.mp4\n    (mime) video/mp4\n" +
            "    (width) 3840\n    (height) 2160\n    (bytes) 5\n    (sha256) abc\n    (duration) 12.5"));

        var loaded = vault.Scan().Guides.Single();
        Assert.False(Assert.Single(loaded.Media).IsImage);
        vault.AddMedia(loaded, Picture(), null, null);

        var after = File.ReadAllText(path);
        Assert.Contains("(duration) 12.5", after);
        Assert.Contains("(file) media/clip.mp4", after);
        Assert.Equal(2, vault.Scan().Guides.Single().Media.Count);
    }

    [Fact]
    public void RemovingMediaBinsTheFileAndForgetsTheItem()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        var item = vault.AddMedia(guide, Picture(), null, null);
        vault.RemoveMedia(guide, item);
        Assert.Single(_trashed);
        Assert.Empty(vault.Scan().Guides.Single().Media);
    }

    [Fact]
    public void ALocalGameThatResolvesIsRenamedAndRewritten()
    {
        var vault = NewVault();
        var local = GameId.Parse("local:3fa91c20-1111-2222-3333-444444444444")!;
        var game = vault.EnsureGame(local, "Hades", HadesStores);
        vault.CreateGuide(game, "Notes", new PlayedOn());
        Assert.Equal("hades-local-3fa91c20", Path.GetFileName(game.Folder));

        vault.RemapGame(game, Hades);

        var after = vault.Scan().Games.Single();
        Assert.Equal(Hades, after.Id);
        Assert.Equal("hades-Q63952880", Path.GetFileName(after.Folder));
        Assert.Single(after.Guides);
    }

    [Fact]
    public void RemappingAGameToTheIdItAlreadyHasChangesNothing()
    {
        var vault = NewVault();
        var game = vault.EnsureGame(Hades, "Hades", HadesStores);
        vault.CreateGuide(game, "Notes", new PlayedOn());
        var folder = game.Folder;

        vault.RemapGame(game, Hades);

        Assert.Equal(folder, game.Folder);
        Assert.Equal(folder, vault.Scan().Games.Single().Folder);
        Assert.Empty(_trashed);
    }

    [Fact]
    public void TwoFoldersNeverShareOneGameId()
    {
        var vault = NewVault();
        var real = vault.EnsureGame(Hades, "Hades", HadesStores);
        vault.CreateGuide(real, "Notes", new PlayedOn());
        var local = vault.EnsureGame(GameId.NewLocal(), "Hades (Epic)", new[] { new StoreListing("epic", "min", "Hades") });
        vault.CreateGuide(local, "Notes", new PlayedOn());
        vault.CreateGuide(local, "Fishing", new PlayedOn());

        vault.RemapGame(local, Hades);

        var game = Assert.Single(vault.Scan().Games);
        Assert.Equal(3, game.Guides.Count);
        Assert.Equal(new[] { "steam:1145360", "epic:min" }, game.Stores.Select(s => s.Key));
        Assert.Contains(local.Folder, _trashed);
    }

    [Fact]
    public void ADamagedGameFileIsListedAndTheRestStillLoads()
    {
        var vault = NewVault();
        WriteSample(vault);
        var bad = Path.Combine(vault.Root, "games", "broken-game");
        Directory.CreateDirectory(bad);
        File.WriteAllText(Path.Combine(bad, "game.piml"), "(format) 1\n(id) nonsense\n(title) X\n");

        var snapshot = vault.Scan();
        Assert.Single(snapshot.Games);
        Assert.Equal("game.piml", Assert.Single(snapshot.Damaged).File);
    }

    [Fact]
    public void RenamingAGuideCanRenameItsFolderToMatch()
    {
        var vault = NewVault();
        var guide = WriteSample(vault);
        guide.Title = "Elysium, finally";
        vault.SaveGuide(guide);
        vault.TidyFolder(guide);
        Assert.StartsWith("elysium-finally-", Path.GetFileName(guide.Folder));
        Assert.Equal("Elysium, finally", vault.Scan().Guides.Single().Title);
        Assert.Equal("Stay in the lower-left corner.\n", vault.ReadEntry(guide, guide.Entries[0]));
    }
}
