using Cogas.Models;
using Cogas.Models.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuideSlugTests
{
    [Theory]
    [InlineData("Hades II: Deluxe Edition!", "hades-ii-deluxe-edition")]
    [InlineData("  --  ", "untitled")]
    [InlineData("", "untitled")]
    [InlineData("ゼルダの伝説", "ゼルダの伝説")]
    [InlineData("Ünïcödé Über", "ünïcödé-über")]
    [InlineData("a__b  c", "a-b-c")]
    public void SlugFollowsTheFormatRule(string text, string expected) =>
        Assert.Equal(expected, GuideSlug.Of(text));

    [Fact]
    public void SlugIsCutToFortyEightCharacters() =>
        Assert.Equal(48, GuideSlug.Of(new string('a', 300)).Length);

    [Fact]
    public void ACutSlugNeverEndsInADash()
    {
        var slug = GuideSlug.Of(new string('a', 47) + " bcd");
        Assert.Equal(new string('a', 47), slug);
    }

    [Fact]
    public void GameFolderUsesTheWikidataNumber() =>
        Assert.Equal("hades-Q63952880", GuideSlug.GameFolder("Hades", GameId.Parse("wd:Q63952880")!));

    [Fact]
    public void GameFolderUsesEightHexOfALocalId() =>
        Assert.Equal("my-itch-game-local-3fa91c20",
            GuideSlug.GameFolder("My Itch Game", GameId.Parse("local:3fa91c20-1111-2222-3333-444444444444")!));

    [Fact]
    public void GuideFolderUsesEightHexOfTheGuideId() =>
        Assert.Equal("getting-through-elysium-7c1f0c5e",
            GuideSlug.GuideFolder("Getting through Elysium", Guid.Parse("7c1f0c5e-9a3b-4f8e-b1d2-6a4e2f0b9c11")));

    [Fact]
    public void EntryFileIsNumberedAndSlugged() =>
        Assert.Equal("entries/01-the-twin-bosses.md", GuideSlug.EntryFile(1, "The twin bosses"));

    [Theory]
    [InlineData("e1", true)]
    [InlineData("a-b-c", true)]
    [InlineData("-a", false)]
    [InlineData("@index", false)]
    [InlineData("E1", false)]
    [InlineData("", false)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]
    public void EntryIdsMatchTheGrammar(string id, bool ok) => Assert.Equal(ok, GuideSlug.IsEntryId(id));

    [Theory]
    [InlineData("wd:Q1", true)]
    [InlineData("wd:Q0", false)]
    [InlineData("wd:1", false)]
    [InlineData("local:3fa91c20-1111-2222-3333-444444444444", true)]
    [InlineData("local:nope", false)]
    [InlineData("igdb:5", false)]
    public void GameIdsAreValidated(string raw, bool ok) => Assert.Equal(ok, GameId.Parse(raw) != null);

    [Theory]
    [InlineData("Q63952880", "wd:Q63952880")]
    [InlineData(" q63952880 ", "wd:Q63952880")]
    [InlineData("wd:Q63952880", "wd:Q63952880")]
    [InlineData("https://www.wikidata.org/wiki/Q63952880", "wd:Q63952880")]
    [InlineData("https://www.wikidata.org/wiki/Q63952880#P31", "wd:Q63952880")]
    [InlineData("Hades", null)]
    public void AUserCanPasteAWikidataIdOrUrl(string input, string? expected) =>
        Assert.Equal(expected, GameId.FromUserInput(input)?.Value);

    [Fact]
    public void EveryStoreHasAKeyThatRoundTrips()
    {
        foreach (var source in Enum.GetValues<GameSource>())
            Assert.Equal(source, StoreKeys.Source(StoreKeys.Of(source)));
        Assert.Equal("msstore", StoreKeys.Of(GameSource.WindowsStore));
        Assert.Equal("battlenet", StoreKeys.Of(GameSource.BattleNet));
        Assert.Null(StoreKeys.Source("itch"));
        Assert.Equal("itch", StoreKeys.Display("itch"));
        Assert.Equal("GOG", StoreKeys.Display("gog"));
    }
}
