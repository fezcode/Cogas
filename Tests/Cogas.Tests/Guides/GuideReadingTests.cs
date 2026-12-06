using Cogas.Models.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuideReadingTests
{
    static readonly Guid ElysiumId = Guid.Parse("7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11");
    static readonly Guid FishingId = Guid.Parse("11111111-2222-3333-4444-555555555555");
    static readonly Guid CelesteId = Guid.Parse("99999999-2222-3333-4444-555555555555");

    readonly Dictionary<(Guid, string), string> _bodies = new();
    readonly VaultGuide _elysium, _fishing, _celeste;
    readonly GuideLibrary _library;

    public GuideReadingTests()
    {
        var hades = new VaultGame { Folder = "h", Id = GameId.Parse("wd:Q63952880")!, Title = "Hades" };
        var celeste = new VaultGame { Folder = "c", Id = GameId.Parse("wd:Q24693428")!, Title = "Celeste" };

        var corner = new GuideEntry { Id = "e3", Title = "The safe corner" };
        var bosses = new GuideEntry { Id = "e1", Title = "The twin bosses", Tags = { "boss", "Elysium" }, Children = { corner } };
        var build = new GuideEntry { Id = "e2", Title = "Build that worked", Tags = { "Boss" } };
        _elysium = new VaultGuide { Folder = "g1", Id = ElysiumId, Title = "Getting through Elysium", Game = hades, Entries = { bosses, build } };

        var spots = new GuideEntry { Id = "e1", Title = "River spots" };
        _fishing = new VaultGuide { Folder = "g2", Id = FishingId, Title = "Fishing spots", Summary = "Every pond.", Game = hades, Entries = { spots } };

        var berry = new GuideEntry { Id = "e1", Title = "Strawberries", Tags = { "boss" } };
        _celeste = new VaultGuide { Folder = "g3", Id = CelesteId, Title = "Chapter notes", Game = celeste, Entries = { berry } };

        _bodies[(ElysiumId, "e1")] = "Both of them. See [the corner](guide:e3) and [the build](guide:e2).\n";
        _bodies[(ElysiumId, "e3")] =
            "## Positioning\n\nHug the pillar near the [Styx](guide:@index) gate.\n\n## When it fails\n\n### Positioning\n\nAgain.\n";
        _bodies[(ElysiumId, "e2")] =
            "Shield. Back to [the corner](guide:e3#when-it-fails), [twice](guide:e3), [gone](guide:e9), " +
            "[no heading](guide:e3#nope), [bad](guide:E3), and [fish](guide:11111111-2222-3333-4444-555555555555/e1).\n" +
            "Also [the web](https://example.com) and ![pic](media/a.webp).\n";
        _bodies[(FishingId, "e1")] =
            "The lower pond, after [Elysium](guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/) and " +
            "[the corner](guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/e3#positioning). " +
            "A very long sentence follows so that the snippet has to be cut somewhere sensible rather than shown whole, " +
            "which is what happens when the trout finally bites at dusk near the willow tree by the bend.\n";
        _bodies[(CelesteId, "e1")] = "Dash twice.\n";

        _library = new GuideLibrary(new[] { _elysium, _fishing, _celeste },
            (g, e) => _bodies.GetValueOrDefault((g.Id, e.Id), ""));
    }

    // ---- outline ----

    [Fact]
    public void TheOutlineNumbersNestedEntries()
    {
        var outline = GuideOutline.Build(_elysium, _library);
        Assert.Equal(new[] { "1", "1.1", "2" }, GuideOutline.Flatten(outline).Select(n => n.Number));
        Assert.Equal(new[] { 1, 2, 1 }, GuideOutline.Flatten(outline).Select(n => n.Depth));
        Assert.Equal("e3", outline[0].Children[0].Entry.Id);
    }

    [Fact]
    public void AnEntrysHeadingsSitUnderItWithDistinctAnchors()
    {
        var headings = GuideOutline.Build(_elysium, _library)[0].Children[0].Headings;
        Assert.Equal(new[] { "Positioning", "When it fails", "Positioning" }, headings.Select(h => h.Text));
        Assert.Equal(new[] { "positioning", "when-it-fails", "positioning-2" }, headings.Select(h => h.Anchor));
        Assert.Equal(new[] { 2, 2, 3 }, headings.Select(h => h.Level));
    }

    [Fact]
    public void RawHtmlIsTextNotMarkup()
    {
        Assert.Contains("<b>bold</b>", GuideMarkdown.PlainText("Some <b>bold</b> words"));
        Assert.Equal("<script>alert(1)</script>", GuideMarkdown.PlainText("<script>alert(1)</script>"));
    }

    // ---- links ----

    [Theory]
    [InlineData("guide:e2", null, "e2", null)]
    [InlineData("guide:e2#the-safe-corner", null, "e2", "the-safe-corner")]
    [InlineData("guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/", "7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11", null, null)]
    [InlineData("guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/e2", "7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11", "e2", null)]
    [InlineData("guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/e2#phase-two", "7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11", "e2", "phase-two")]
    public void GuideTargetsParse(string target, string? guide, string? entry, string? anchor)
    {
        var link = GuideLink.Parse(target)!;
        Assert.Equal(guide, link.GuideId?.ToString("D"));
        Assert.Equal(entry, link.EntryId);
        Assert.Equal(anchor, link.Anchor);
        Assert.False(link.IsIndexMark);
    }

    [Theory]
    [InlineData("guide:")]
    [InlineData("guide:#anchor")]
    [InlineData("guide:E2")]
    [InlineData("guide:e2#")]
    [InlineData("guide:not-a-guid/e2")]
    [InlineData("guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/#anchor")]
    [InlineData("guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11")]
    [InlineData("guide:@other")]
    [InlineData("https://example.com")]
    public void MalformedTargetsDoNotParse(string target) => Assert.Null(GuideLink.Parse(target));

    [Fact]
    public void TheIndexMarkIsItsOwnKindOfTarget() => Assert.True(GuideLink.Parse("guide:@index")!.IsIndexMark);

    [Fact]
    public void LinksResolveInThisGuideAnotherGuideAndToHeadings()
    {
        var same = GuideLinks.Resolve("guide:e3", _elysium, _library)!;
        Assert.Same(_elysium, same.Guide);
        Assert.Equal("e3", same.Entry!.Id);

        var heading = GuideLinks.Resolve("guide:e3#positioning-2", _elysium, _library)!;
        Assert.Equal("positioning-2", heading.Anchor);

        var other = GuideLinks.Resolve("guide:11111111-2222-3333-4444-555555555555/e1", _elysium, _library)!;
        Assert.Same(_fishing, other.Guide);

        var whole = GuideLinks.Resolve("guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/", _fishing, _library)!;
        Assert.Same(_elysium, whole.Guide);
        Assert.Null(whole.Entry);
    }

    [Fact]
    public void ALinkToSomethingMissingDoesNotResolve()
    {
        Assert.Null(GuideLinks.Resolve("guide:e9", _elysium, _library));
        Assert.Null(GuideLinks.Resolve("guide:e3#nope", _elysium, _library));
        Assert.Null(GuideLinks.Resolve("guide:22222222-2222-3333-4444-555555555555/e1", _elysium, _library));
        Assert.Null(GuideLinks.Resolve("guide:@index", _elysium, _library));
    }

    [Fact]
    public void BrokenLinksAreListedForTheEditor()
    {
        var broken = GuideLinks.Broken(_elysium, _library);
        Assert.Equal(new[] { "guide:e9", "guide:e3#nope", "guide:E3" }, broken.Select(b => b.Target));
        Assert.All(broken, b => Assert.Equal("e2", b.Entry.Id));
        Assert.Equal("gone", broken[0].Text);
    }

    [Fact]
    public void AnEntryKnowsWhoRefersToIt()
    {
        var back = GuideLinks.Backlinks(_library);
        var toCorner = back[(ElysiumId, "e3")].Select(s => s.Guide.Title + "/" + s.Entry.Id).ToList();
        Assert.Equal(new[] { "Getting through Elysium/e1", "Getting through Elysium/e2", "Fishing spots/e1" }, toCorner);
        Assert.Equal("e1", Assert.Single(back[(ElysiumId, "")]).Entry.Id);
        Assert.Empty(back[(CelesteId, "e1")]);
    }

    [Fact]
    public void ALinkWrittenForAnotherGuideNamesIt()
    {
        var corner = _elysium.Find("e3")!;
        Assert.Equal("guide:e3", GuideLink.To(_elysium, _elysium, corner));
        Assert.Equal("guide:e3#positioning", GuideLink.To(_elysium, _elysium, corner, "positioning"));
        Assert.Equal("guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/e3", GuideLink.To(_fishing, _elysium, corner));
        Assert.Equal("guide:7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11/", GuideLink.To(_fishing, _elysium, null));
    }

    // ---- index ----

    [Fact]
    public void TheIndexOfOneGuideGathersTagsTitlesAndMarkedTerms()
    {
        var index = GuideIndex.Build(_library, GuideScope.Guide, _elysium);
        Assert.Equal(
            new[] { "boss", "Build that worked", "Elysium", "Getting through Elysium", "Styx", "The safe corner", "The twin bosses" },
            index.Select(t => t.Term));

        var boss = index[0];
        Assert.Equal(new[] { "e1", "e2" }, boss.Places.Select(p => p.Entry!.Id));
        Assert.Equal("B", boss.Letter);

        var styx = index.Single(t => t.Term == "Styx");
        Assert.Equal(IndexSource.MarkedTerm, Assert.Single(styx.Places).Source);
        Assert.Equal("e3", styx.Places[0].Entry!.Id);

        Assert.Null(index.Single(t => t.Term == "Getting through Elysium").Places[0].Entry);
    }

    [Fact]
    public void TheIndexWidensWithItsScope()
    {
        var game = GuideIndex.Build(_library, GuideScope.Game, _elysium);
        Assert.Contains(game, t => t.Term == "Fishing spots");
        Assert.DoesNotContain(game, t => t.Term == "Strawberries");
        Assert.Equal(2, game.Single(t => t.Term == "boss").Places.Count);

        var vault = GuideIndex.Build(_library, GuideScope.Vault, _elysium);
        Assert.Contains(vault, t => t.Term == "Strawberries");
        Assert.Equal(3, vault.Single(t => t.Term == "boss").Places.Count);
    }

    [Fact]
    public void TermsThatDoNotStartWithALetterFileUnderHash()
    {
        var entry = new GuideEntry { Id = "e1", Title = "100% run" };
        var guide = new VaultGuide { Folder = "x", Id = Guid.NewGuid(), Title = "Zed", Entries = { entry } };
        var index = GuideIndex.Build(new GuideLibrary(new[] { guide }, (_, _) => ""), GuideScope.Vault, null);
        Assert.Equal(new[] { "#", "Z" }, index.Select(t => t.Letter));
    }

    // ---- search ----

    [Fact]
    public void SearchFindsWordsInTitlesAndBodiesWithinScope()
    {
        var hits = GuideSearch.Find(_library, GuideScope.Guide, _elysium, "pillar");
        Assert.Equal("e3", Assert.Single(hits).Entry!.Id);
        Assert.Contains("pillar", hits[0].Snippet);

        Assert.Empty(GuideSearch.Find(_library, GuideScope.Guide, _elysium, "trout"));
        Assert.Single(GuideSearch.Find(_library, GuideScope.Game, _elysium, "trout"));
        Assert.Single(GuideSearch.Find(_library, GuideScope.Vault, _elysium, "DASH"));
        Assert.Empty(GuideSearch.Find(_library, GuideScope.Vault, _elysium, "   "));
    }

    [Fact]
    public void EveryWordMustMatchAndTitleHitsComeFirst()
    {
        Assert.Empty(GuideSearch.Find(_library, GuideScope.Vault, null, "pillar trout"));
        var hits = GuideSearch.Find(_library, GuideScope.Vault, null, "corner");
        Assert.True(hits.Count >= 3);
        Assert.True(hits[0].InTitle);
        Assert.Equal("The safe corner", hits[0].Entry!.Title);
    }

    [Fact]
    public void AGuideIsFoundByItsOwnTitleOrSummary()
    {
        var hit = Assert.Single(GuideSearch.Find(_library, GuideScope.Vault, null, "pond every"));
        Assert.Same(_fishing, hit.Guide);
        Assert.Null(hit.Entry);
    }

    [Fact]
    public void ALongBodyGivesAShortSnippetAroundTheWord()
    {
        var hit = GuideSearch.Find(_library, GuideScope.Vault, null, "willow").Single();
        Assert.Contains("willow", hit.Snippet);
        Assert.True(hit.Snippet.Length <= 124);
        Assert.StartsWith("…", hit.Snippet);
    }
}
