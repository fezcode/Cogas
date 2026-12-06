using System.Text;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Cogas.Models.Guides;

public sealed record MarkdownHeading(int Level, string Text);

public sealed record MarkdownLink(string Target, string Text, bool IsImage);

/// <summary>
/// Entry files are CommonMark with no raw HTML (format 3.4). This is the one place
/// that decides how they are parsed, so the outline, the index and the reader agree.
/// </summary>
public static class GuideMarkdown
{
    static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().Build();

    /// <summary>
    /// Parses an entry. Text the parser gives up on (quotes or lists nested hundreds
    /// deep, which no one writes by hand) is returned as one plain paragraph rather
    /// than as an error: one bad file must not stop every other guide from opening.
    /// </summary>
    public static MarkdownDocument Parse(string? markdown)
    {
        try
        {
            return Markdown.Parse(markdown ?? "", Pipeline);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            var paragraph = new ParagraphBlock { Inline = new ContainerInline() };
            paragraph.Inline.AppendChild(new LiteralInline(markdown ?? ""));
            return new MarkdownDocument { paragraph };
        }
    }

    public static List<MarkdownHeading> Headings(string? markdown) =>
        Parse(markdown).Descendants<HeadingBlock>()
            .Select(h => new MarkdownHeading(h.Level, PlainText(h.Inline).Trim()))
            .Where(h => h.Text.Length > 0)
            .ToList();

    public static List<MarkdownLink> Links(string? markdown) =>
        Parse(markdown).Descendants<LinkInline>()
            .Where(l => !string.IsNullOrEmpty(l.Url))
            .Select(l => new MarkdownLink(l.Url!, PlainText(l).Trim(), l.IsImage))
            .ToList();

    /// <summary>The words a reader sees, for search and snippets.</summary>
    public static string PlainText(string? markdown)
    {
        var sb = new StringBuilder();
        foreach (var block in Parse(markdown).Descendants<LeafBlock>())
        {
            if (block.Inline != null) Append(sb, block.Inline);
            else if (block is CodeBlock code) sb.Append(code.Lines.ToString());
            sb.Append(' ');
        }
        return Collapse(sb.ToString());
    }

    public static string PlainText(ContainerInline? inline)
    {
        var sb = new StringBuilder();
        if (inline != null) Append(sb, inline);
        return Collapse(sb.ToString());
    }

    static void Append(StringBuilder sb, Inline inline)
    {
        switch (inline)
        {
            case LiteralInline literal: sb.Append(literal.Content.ToString()); break;
            case CodeInline code: sb.Append(code.Content); break;
            case LineBreakInline: sb.Append(' '); break;
            case ContainerInline container:
                foreach (var child in container) Append(sb, child);
                break;
        }
    }

    static string Collapse(string text)
    {
        var sb = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) { space = sb.Length > 0; continue; }
            if (space) sb.Append(' ');
            space = false;
            sb.Append(c);
        }
        return sb.ToString();
    }
}
