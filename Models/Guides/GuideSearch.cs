namespace Cogas.Models.Guides;

public sealed record SearchHit(VaultGuide Guide, GuideEntry? Entry, string Snippet, bool InTitle);

/// <summary>Full text over titles and bodies, held in memory. A vault is small; it needs no engine.</summary>
public static class GuideSearch
{
    public static List<SearchHit> Find(GuideLibrary library, GuideScope scope, VaultGuide? current, string? query, int max = 100)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var hits = new List<SearchHit>();
        if (words.Length == 0) return hits;

        foreach (var guide in library.InScope(scope, current))
        {
            if (All(words, guide.Title + " " + guide.Summary))
                hits.Add(new SearchHit(guide, null, guide.Summary ?? "", true));

            foreach (var entry in guide.AllEntries)
            {
                var text = GuideMarkdown.PlainText(library.Body(guide, entry));
                var inTitle = All(words, entry.Title);
                if (!inTitle && !All(words, entry.Title + " " + string.Join(" ", entry.Tags) + " " + text)) continue;
                hits.Add(new SearchHit(guide, entry, Snippet(text, words), inTitle));
            }
        }

        return hits.OrderBy(h => h.InTitle ? 0 : 1).Take(max).ToList();
    }

    static bool All(string[] words, string text) =>
        words.All(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>About a line of text around the first word found, cut at word edges.</summary>
    public static string Snippet(string text, string[] words, int width = 120)
    {
        if (text.Length <= width) return text;
        var at = words.Select(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0)
            .DefaultIfEmpty(0).Min();
        var start = Math.Max(0, at - width / 3);
        if (start > 0)
        {
            var space = text.IndexOf(' ', start);
            if (space >= 0 && space < at) start = space + 1;
        }
        var end = Math.Min(text.Length, start + width);
        if (end < text.Length)
        {
            var space = text.LastIndexOf(' ', end - 1);
            if (space > at) end = space;
        }
        return (start > 0 ? "…" : "") + text[start..end].Trim() + (end < text.Length ? "…" : "");
    }
}
