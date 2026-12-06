namespace Cogas.Models.Guides;

public enum IndexSource
{
    Tag,
    EntryTitle,
    GuideTitle,
    MarkedTerm,
}

public sealed record IndexPlace(VaultGuide Guide, GuideEntry? Entry, IndexSource Source);

public sealed record IndexTerm(string Term, IReadOnlyList<IndexPlace> Places)
{
    /// <summary>The heading it files under: its first letter, or # for anything else.</summary>
    public string Letter
    {
        get
        {
            var first = Term.TrimStart().FirstOrDefault();
            return char.IsLetter(first) ? char.ToUpperInvariant(first).ToString() : "#";
        }
    }
}

/// <summary>
/// The A to Z of a guide, a game or the whole vault: entry tags, entry titles, guide
/// titles and marked terms, each pointing at every place it occurs (format 3.5).
/// </summary>
public static class GuideIndex
{
    public static List<IndexTerm> Build(GuideLibrary library, GuideScope scope, VaultGuide? current)
    {
        var comparer = StringComparer.InvariantCultureIgnoreCase;
        var terms = new Dictionary<string, (string Shown, List<IndexPlace> Places)>(comparer);

        void Add(string? term, VaultGuide guide, GuideEntry? entry, IndexSource source)
        {
            term = term?.Trim();
            if (string.IsNullOrEmpty(term)) return;
            if (!terms.TryGetValue(term, out var slot)) terms[term] = slot = (term, new List<IndexPlace>());
            if (slot.Places.Any(p => p.Guide.Id == guide.Id && p.Entry?.Id == entry?.Id)) return;
            slot.Places.Add(new IndexPlace(guide, entry, source));
        }

        foreach (var guide in library.InScope(scope, current))
        {
            Add(guide.Title, guide, null, IndexSource.GuideTitle);
            foreach (var entry in guide.AllEntries)
            {
                Add(entry.Title, guide, entry, IndexSource.EntryTitle);
                foreach (var tag in entry.Tags) Add(tag, guide, entry, IndexSource.Tag);
                foreach (var link in GuideMarkdown.Links(library.Body(guide, entry)))
                    if (!link.IsImage && link.Target == GuideLink.IndexMark)
                        Add(link.Text, guide, entry, IndexSource.MarkedTerm);
            }
        }

        return terms.Values
            .Select(t => new IndexTerm(t.Shown, t.Places))
            .OrderBy(t => t.Letter == "#" ? 0 : 1)
            .ThenBy(t => t.Term, comparer)
            .ToList();
    }
}
