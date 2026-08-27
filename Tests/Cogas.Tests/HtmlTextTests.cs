using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class HtmlTextTests
{
    [Fact]
    public void DecodesEntities()
    {
        // Steam sends short_description with entities already encoded.
        Assert.Equal("The \"Perpetual Testing Initiative\"",
            HtmlText.ToPlainText("The &quot;Perpetual Testing Initiative&quot;"));
        Assert.Equal("Portal 2 & friends", HtmlText.ToPlainText("Portal 2 &amp; friends"));
    }

    [Fact]
    public void StripsTags()
    {
        Assert.Equal("Minimum: Windows 7",
            HtmlText.ToPlainText("<strong>Minimum:</strong> Windows 7"));
    }

    [Fact]
    public void TurnsBreaksAndListItemsIntoLines()
    {
        // pc_requirements is a <ul> of <li> rows; flattening it to one line is unreadable.
        var text = HtmlText.ToPlainText(
            "<strong>Minimum:</strong><br><ul class=\"bb_ul\">" +
            "<li><strong>OS:</strong> Windows 7<br></li>" +
            "<li><strong>Processor:</strong> 3.0 GHz</li></ul>");

        Assert.Equal("Minimum:\nOS: Windows 7\nProcessor: 3.0 GHz", text);
    }

    [Fact]
    public void CollapsesRunsOfWhitespace()
    {
        Assert.Equal("a b", HtmlText.ToPlainText("a   \t  b"));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("plain text", "plain text")]
    public void HandlesEmptyAndPlainInput(string? input, string expected) =>
        Assert.Equal(expected, HtmlText.ToPlainText(input));

    [Fact]
    public void DoesNotLeaveBlankLinesBehind()
    {
        Assert.Equal("a\nb", HtmlText.ToPlainText("a<br><br><br>b"));
    }
}
