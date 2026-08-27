using System.Net;
using System.Text.RegularExpressions;

namespace Cogas.Models;

/// <summary>
/// Flattens the small amount of HTML Steam's store payload carries into plain text.
///
/// Not a parser and not trying to be: appdetails puts entities in short_description
/// and a whole &lt;ul&gt; in pc_requirements, and both land in TextBlocks that would
/// otherwise show the markup verbatim.
/// </summary>
public static class HtmlText
{
    // Row separators first, so a requirements list keeps one item per line.
    static readonly Regex LineBreaks = new(@"<\s*(br|/li|/p|/div|/tr)\s*/?\s*>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static readonly Regex Tags = new("<[^>]*>", RegexOptions.Compiled);

    // Runs of spaces and tabs, but never newlines: those carry the line structure.
    static readonly Regex Spaces = new(@"[^\S\n]+", RegexOptions.Compiled);

    static readonly Regex BlankLines = new(@"\n{2,}", RegexOptions.Compiled);

    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return "";

        var text = LineBreaks.Replace(html, "\n");
        text = Tags.Replace(text, "");
        text = WebUtility.HtmlDecode(text);

        // Decoding can reveal &nbsp; as U+00A0, which is not matched by \s in .NET's
        // default mode and would survive as a stray character at a line end.
        text = text.Replace(' ', ' ');

        text = Spaces.Replace(text, " ");
        text = BlankLines.Replace(text, "\n");

        return string.Join("\n", text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
    }
}
