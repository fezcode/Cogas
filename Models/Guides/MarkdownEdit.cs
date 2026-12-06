namespace Cogas.Models.Guides;

/// <summary>The text and selection after a toolbar action.</summary>
public sealed record TextEdit(string Text, int SelectionStart, int SelectionEnd);

/// <summary>What the editor's toolbar does to the Markdown, as plain text operations.</summary>
public static class MarkdownEdit
{
    /// <summary>Wraps the selection in a marker (** for bold, * for italic), or unwraps it if it already is.</summary>
    public static TextEdit Wrap(string text, int start, int end, string marker, string placeholder)
    {
        (start, end) = Order(text, start, end);
        var selected = text[start..end];

        if (start >= marker.Length && end + marker.Length <= text.Length &&
            text.AsSpan(start - marker.Length, marker.Length).SequenceEqual(marker) &&
            text.AsSpan(end, marker.Length).SequenceEqual(marker))
        {
            var unwrapped = text[..(start - marker.Length)] + selected + text[(end + marker.Length)..];
            return new TextEdit(unwrapped, start - marker.Length, end - marker.Length);
        }

        if (selected.Length == 0) selected = placeholder;
        var wrapped = text[..start] + marker + selected + marker + text[end..];
        return new TextEdit(wrapped, start + marker.Length, start + marker.Length + selected.Length);
    }

    /// <summary>Puts a prefix ("## ", "- ") on every line the selection touches, or takes it off if all have it.</summary>
    public static TextEdit PrefixLines(string text, int start, int end, string prefix)
    {
        (start, end) = Order(text, start, end);
        var lineStart = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
        var lineEnd = text.IndexOf('\n', end);
        if (lineEnd < 0) lineEnd = text.Length;

        var lines = text[lineStart..lineEnd].Split('\n');
        var all = lines.All(l => l.StartsWith(prefix, StringComparison.Ordinal));
        var changed = string.Join("\n", lines.Select(l => all ? l[prefix.Length..] : prefix + l));
        var result = text[..lineStart] + changed + text[lineEnd..];
        return new TextEdit(result, lineStart, lineStart + changed.Length);
    }

    /// <summary>Puts a block (a picture, a link) at the caret, replacing any selection.</summary>
    public static TextEdit Insert(string text, int start, int end, string inserted, bool ownLine = false)
    {
        (start, end) = Order(text, start, end);
        if (ownLine)
        {
            var before = start > 0 && text[start - 1] != '\n' ? "\n\n" : start > 1 && text[start - 2] != '\n' ? "\n" : "";
            var after = end < text.Length && text[end] != '\n' ? "\n\n" : "\n";
            inserted = before + inserted + after;
        }
        var result = text[..start] + inserted + text[end..];
        return new TextEdit(result, start + inserted.Length, start + inserted.Length);
    }

    /// <summary>A link around the selection; with nothing selected the label is used.</summary>
    public static TextEdit Link(string text, int start, int end, string target, string label)
    {
        (start, end) = Order(text, start, end);
        var shown = end > start ? text[start..end] : label;
        var link = $"[{Escape(shown)}]({target})";
        return new TextEdit(text[..start] + link + text[end..], start + link.Length, start + link.Length);
    }

    public static string Image(string alt, string file) => $"![{Escape(alt)}]({file})";

    static string Escape(string label) => label.Replace("[", @"\[").Replace("]", @"\]");

    static (int, int) Order(string text, int start, int end)
    {
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, 0, text.Length);
        return start <= end ? (start, end) : (end, start);
    }
}
