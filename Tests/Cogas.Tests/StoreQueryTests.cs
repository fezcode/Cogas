using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class StoreQueryTests
{
    static readonly string[] KnownTags = { "FPS", "Looter Shooter", "Turn-Based Strategy", "Roguelike" };

    static bool Known(string fragment) =>
        KnownTags.Any(t => t.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void PlainWordsAreATitleSearch()
    {
        var q = StoreQuery.Parse("half life 2", Known);
        Assert.Equal("half life 2", q.Term);
        Assert.Empty(q.Tags);
    }

    [Fact]
    public void TagTokenIsExtracted()
    {
        var q = StoreQuery.Parse("borderlands tag:fps", Known);
        Assert.Equal("borderlands", q.Term);
        Assert.Equal(new[] { "fps" }, q.Tags);
    }

    [Fact]
    public void MultiWordTagsExtendWhileTheyStillMatchARealTag()
    {
        // "looter shooter" is a real tag, so the second word joins the token...
        var q = StoreQuery.Parse("tag:looter shooter", Known);
        Assert.Equal("", q.Term);
        Assert.Equal(new[] { "looter shooter" }, q.Tags);

        // ...but "fps portal" matches nothing, so "portal" falls back to the title.
        q = StoreQuery.Parse("tag:fps portal", Known);
        Assert.Equal("portal", q.Term);
        Assert.Equal(new[] { "fps" }, q.Tags);
    }

    [Fact]
    public void MultipleTagsCombine()
    {
        var q = StoreQuery.Parse("tag:fps tag:roguelike", Known);
        Assert.Equal(new[] { "fps", "roguelike" }, q.Tags);
    }

    [Fact]
    public void ExplicitTitleTokenEndsATag()
    {
        var q = StoreQuery.Parse("tag:turn-based strategy title:heroes", Known);
        Assert.Equal("heroes", q.Term);
        Assert.Equal(new[] { "turn-based strategy" }, q.Tags);
    }

    [Fact]
    public void WithoutAKnownTagListEveryWordAfterTagJoinsIt()
    {
        // No list to consult means no basis to cut a tag short.
        var q = StoreQuery.Parse("tag:anything at all");
        Assert.Equal("", q.Term);
        Assert.Equal(new[] { "anything at all" }, q.Tags);
    }

    [Fact]
    public void EmptyAndWhitespaceQueriesStayEmpty()
    {
        var q = StoreQuery.Parse("   ", Known);
        Assert.Equal("", q.Term);
        Assert.Empty(q.Tags);
    }
}
