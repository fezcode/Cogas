namespace Cogas.Models;

/// <summary>
/// The Steam search box's little grammar: plain words search titles, and
/// <c>tag:</c> tokens narrow by tag — <c>borderlands tag:looter shooter</c>.
///
/// Tags may span words ("Turn-Based Strategy"), so after a <c>tag:</c> the words
/// that follow keep joining the tag only while the growing phrase still looks like
/// a real tag — <c>tag:looter shooter</c> stays one tag, while in
/// <c>tag:fps portal</c> the "portal" falls back to the title because no tag
/// contains "fps portal". An explicit <c>title:</c> always ends a tag.
/// </summary>
public sealed record StoreQuery(string Term, IReadOnlyList<string> Tags)
{
    public static StoreQuery Parse(string input, Func<string, bool>? isKnownTagFragment = null)
    {
        var tags = new List<string>();
        var title = new List<string>();
        List<string>? tag = null;

        void CloseTag()
        {
            if (tag is { Count: > 0 }) tags.Add(string.Join(' ', tag));
            tag = null;
        }

        foreach (var token in input.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (token.StartsWith("tag:", StringComparison.OrdinalIgnoreCase))
            {
                CloseTag();
                tag = new List<string>();
                if (token.Length > 4) tag.Add(token[4..]);
            }
            else if (token.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
            {
                CloseTag();
                if (token.Length > 6) title.Add(token[6..]);
            }
            else if (tag != null &&
                     (isKnownTagFragment == null || isKnownTagFragment(string.Join(' ', tag.Append(token)))))
            {
                tag.Add(token);
            }
            else
            {
                CloseTag();
                title.Add(token);
            }
        }
        CloseTag();

        return new StoreQuery(string.Join(' ', title), tags);
    }
}
