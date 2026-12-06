using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Cogas.Views.Guides;
using Xunit;

namespace Cogas.Tests.Guides;

public class MarkdownViewTests
{
    static MarkdownView Render(string markdown, Func<string, bool>? check = null) =>
        new() { LinkCheck = check, Markdown = markdown };

    static IEnumerable<Control> All(Panel panel)
    {
        foreach (var child in panel.Children)
        {
            yield return child;
            if (child is Panel p)
                foreach (var c in All(p)) yield return c;
            if (child is Border { Child: Panel bp })
                foreach (var c in All(bp)) yield return c;
        }
    }

    static string TextOf(TextBlock block) => string.Concat(block.Inlines!.OfType<Run>().Select(r => r.Text));

    [Fact]
    public void BlocksBecomeClassedControlsInOrder()
    {
        var view = Render("Intro.\n\n## Positioning\n\n- one\n- two\n\n> quoted\n\n```\ncode here\n```\n\n---\n");
        Assert.Equal(new[] { "md-p", "md-h2", "md-list", "md-quote", "md-code", "md-rule" },
            view.Children.Select(c => c.Classes.First(x => x.StartsWith("md-"))));
        Assert.Equal("Intro.", TextOf((TextBlock)view.Children[0]));
    }

    [Fact]
    public void HeadingsCarryTheSameAnchorsAsTheOutline()
    {
        var view = Render("## Positioning\n\ntext\n\n## When it fails\n\n### Positioning\n");
        Assert.Equal("Positioning", TextOf((TextBlock)view.FindAnchor("positioning")!));
        Assert.Equal("md-h3", view.FindAnchor("positioning-2")!.Classes.First(c => c.StartsWith("md-h")));
        Assert.NotNull(view.FindAnchor("when-it-fails"));
        Assert.Null(view.FindAnchor("nope"));
    }

    [Fact]
    public void EmphasisAndCodeAreStyledRuns()
    {
        var block = (TextBlock)Render("plain **bold** *italic* `code`").Children[0];
        var runs = block.Inlines!.OfType<Run>().ToList();
        Assert.Contains(runs, r => r.Text == "bold" && r.FontWeight == Avalonia.Media.FontWeight.Bold);
        Assert.Contains(runs, r => r.Text == "italic" && r.FontStyle == Avalonia.Media.FontStyle.Italic);
        Assert.Contains(runs, r => r.Text == "code" && r.FontFamily.Name.Contains("Mono"));
    }

    [Fact]
    public void LiveGuideLinksAndWebLinksAreMarkedSpansCarryingTheirTarget()
    {
        var view = Render("See [the corner](guide:e3) or [the wiki](https://example.com/x).", _ => true);
        var block = (TextBlock)view.Children[0];

        Assert.Equal("See the corner or the wiki.", TextOf(block));
        var links = view.LinksIn(block);
        Assert.Equal(new[] { "guide:e3", "https://example.com/x" }, links.Select(l => l.Target));
        Assert.Equal(new[] { "the corner", "the wiki" }, links.Select(l => TextOf(block).Substring(l.Start, l.Length)));
    }

    [Fact]
    public void ClickingInsideALinkRunsTheCommandWithItsTargetAndElsewhereDoesNothing()
    {
        var view = Render("See [the corner](guide:e3).", _ => true);
        var opened = new List<string>();
        view.LinkCommand = ReactiveUI.ReactiveCommand.Create<string>(opened.Add);
        var block = (TextBlock)view.Children[0];

        Assert.False(view.Activate(block, 1));  // "See"
        Assert.True(view.Activate(block, 6));   // inside "the corner"
        Assert.False(view.Activate(block, 14)); // the full stop after it

        Assert.Equal(new[] { "guide:e3" }, opened);
    }

    [Fact]
    public void ABrokenGuideLinkIsStruckThroughNotRemoved()
    {
        var view = Render("Go [there](guide:e9) and [here](guide:BAD).", t => true);
        var block = (TextBlock)view.Children[0];
        Assert.Equal("Go there and here.", TextOf(block));
        Assert.Equal(new[] { "guide:e9", null }, view.LinksIn(block).Select(l => l.Target));

        view = Render("Go [there](guide:e9).", t => false);
        block = (TextBlock)view.Children[0];
        Assert.Equal("Go there.", TextOf(block));
        Assert.Null(Assert.Single(view.LinksIn(block)).Target);
        Assert.False(view.Activate(block, 4));
        var struck = block.Inlines!.OfType<Run>().Single(r => r.Text == "there");
        Assert.Equal(Avalonia.Media.TextDecorations.Strikethrough, struck.TextDecorations);
    }

    [Fact]
    public void AMarkedTermAndAnUnknownSchemeReadAsPlainText()
    {
        var view = Render("The [Styx](guide:@index) and [a file](file:///c:/x) and [js](javascript:alert(1)).");
        var block = (TextBlock)view.Children[0];
        Assert.Empty(view.LinksIn(block));
        Assert.Equal("The Styx and a file and js.", TextOf(block));
    }

    [Fact]
    public void RawHtmlIsShownAsText()
    {
        var view = Render("Some <b>bold</b>\n\n<script>alert(1)</script>\n");
        var text = string.Join("|", view.Children.OfType<TextBlock>().Select(TextOf));
        Assert.Contains("<b>bold</b>", text);
        Assert.Contains("<script>alert(1)</script>", text);
    }

    [Fact]
    public void RemoteAndMissingPicturesBecomeANoteNotARequest()
    {
        var view = Render("![far](https://example.com/a.png)\n\n![near](media/gone.webp)\n\n![up](../../secret.png)\n");
        var notes = view.Children.OfType<TextBlock>().Where(t => t.Classes.Contains("md-note")).Select(t => t.Text).ToList();
        Assert.Equal(new[]
        {
            "A picture from the web is not shown: far", "Missing picture: near", "Missing picture: up",
        }, notes);
    }

    [Fact]
    public void APictureInsideASentenceSplitsTheParagraphAroundIt()
    {
        var view = Render("Before ![x](media/gone.webp) after.");
        Assert.Equal(3, view.Children.Count);
        Assert.Equal("Before ", TextOf((TextBlock)view.Children[0]));
        Assert.Equal(" after.", TextOf((TextBlock)view.Children[2]));
    }

    [Fact]
    public void ListsNumberFromTheirStartAndNest()
    {
        var view = Render("3. three\n4. four\n   - inner\n");
        var grid = (Grid)view.Children[0];
        var markers = grid.Children.OfType<TextBlock>().Where(t => t.Classes.Contains("md-marker")).Select(t => t.Text);
        Assert.Equal(new[] { "3.", "4." }, markers);
        Assert.Contains(All(grid), c => c is Grid g && g != grid && g.Classes.Contains("md-list"));
    }

    [Fact]
    public void ChangingTheTextRedrawsFromScratch()
    {
        var view = Render("## One\n");
        view.Markdown = "## Two\n";
        Assert.Single(view.Children);
        Assert.Null(view.FindAnchor("one"));
        Assert.NotNull(view.FindAnchor("two"));
        view.Markdown = null;
        Assert.Empty(view.Children);
    }
}
