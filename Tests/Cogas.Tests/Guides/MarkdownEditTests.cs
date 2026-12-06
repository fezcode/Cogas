using Cogas.Models.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class MarkdownEditTests
{
    [Fact]
    public void BoldWrapsTheSelectionAndKeepsItSelected()
    {
        var edit = MarkdownEdit.Wrap("hug the pillar", 4, 7, "**", "bold");
        Assert.Equal("hug **the** pillar", edit.Text);
        Assert.Equal("the", edit.Text[edit.SelectionStart..edit.SelectionEnd]);
    }

    [Fact]
    public void BoldOnBoldTakesItOffAgain()
    {
        var edit = MarkdownEdit.Wrap("hug **the** pillar", 6, 9, "**", "bold");
        Assert.Equal("hug the pillar", edit.Text);
        Assert.Equal((4, 7), (edit.SelectionStart, edit.SelectionEnd));
    }

    [Fact]
    public void WithNothingSelectedAPlaceholderIsWrappedAndSelected()
    {
        var edit = MarkdownEdit.Wrap("ab", 1, 1, "*", "italic");
        Assert.Equal("a*italic*b", edit.Text);
        Assert.Equal("italic", edit.Text[edit.SelectionStart..edit.SelectionEnd]);
    }

    [Fact]
    public void ABackwardsOrOutOfRangeSelectionIsTolerated()
    {
        Assert.Equal("**ab**", MarkdownEdit.Wrap("ab", 99, -5, "**", "x").Text);
    }

    [Fact]
    public void AHeadingOrListPrefixTogglesOnEveryLineTouched()
    {
        var text = "one\ntwo\nthree";
        var listed = MarkdownEdit.PrefixLines(text, 2, 6, "- ");
        Assert.Equal("- one\n- two\nthree", listed.Text);
        Assert.Equal("one\ntwo\nthree", MarkdownEdit.PrefixLines(listed.Text, 0, 8, "- ").Text);
        Assert.Equal("one\n## two\nthree", MarkdownEdit.PrefixLines(text, 5, 5, "## ").Text);
    }

    [Fact]
    public void APictureGoesOnItsOwnLine()
    {
        Assert.Equal("before\n\n![](media/a.webp)\n\nafter",
            MarkdownEdit.Insert("beforeafter", 6, 6, "![](media/a.webp)", ownLine: true).Text);
        Assert.Equal("![](media/a.webp)\n", MarkdownEdit.Insert("", 0, 0, "![](media/a.webp)", ownLine: true).Text);
        Assert.Equal("line\n\n![](media/a.webp)\n",
            MarkdownEdit.Insert("line\n", 5, 5, "![](media/a.webp)", ownLine: true).Text);
    }

    [Fact]
    public void ALinkUsesTheSelectionAsItsTextOrElseTheTargetsTitle()
    {
        Assert.Equal("see [the corner](guide:e3) now", MarkdownEdit.Link("see the corner now", 4, 14, "guide:e3", "The safe corner").Text);
        Assert.Equal("see [The safe corner](guide:e3)", MarkdownEdit.Link("see ", 4, 4, "guide:e3", "The safe corner").Text);
        Assert.Equal(@"[a \[b\]](guide:e1)", MarkdownEdit.Link("", 0, 0, "guide:e1", "a [b]").Text);
    }
}
