namespace Cogas.Models.Guides;

public sealed record OutlineHeading(string Text, string Anchor, int Level);

public sealed class OutlineNode
{
    public required GuideEntry Entry { get; init; }

    /// <summary>"1", "1.2", "1.2.1": the entry's place in the reading order.</summary>
    public required string Number { get; init; }
    public required int Depth { get; init; }
    public IReadOnlyList<OutlineHeading> Headings { get; init; } = Array.Empty<OutlineHeading>();
    public List<OutlineNode> Children { get; } = new();

    public IEnumerable<OutlineNode> SelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children)
        foreach (var n in child.SelfAndDescendants())
            yield return n;
    }
}

/// <summary>The tree of entries with each entry's own headings beneath it (format 3.5). Derived, never stored.</summary>
public static class GuideOutline
{
    public static List<OutlineNode> Build(VaultGuide guide, GuideLibrary library) =>
        Build(guide.Entries, e => library.Headings(guide, e), "", 1);

    public static List<OutlineNode> Build(VaultGuide guide, Func<GuideEntry, string> body) =>
        Build(guide.Entries, e => Headings(body(e)), "", 1);

    static List<OutlineNode> Build(List<GuideEntry> entries, Func<GuideEntry, IReadOnlyList<OutlineHeading>> headings,
        string prefix, int depth)
    {
        var nodes = new List<OutlineNode>();
        for (var i = 0; i < entries.Count; i++)
        {
            var number = prefix + (i + 1);
            var node = new OutlineNode
            {
                Entry = entries[i],
                Number = number,
                Depth = depth,
                Headings = headings(entries[i]),
            };
            node.Children.AddRange(Build(entries[i].Children, headings, number + ".", depth + 1));
            nodes.Add(node);
        }
        return nodes;
    }

    /// <summary>A file's headings with their anchors: the text slugged, a repeat getting -2, -3…</summary>
    public static IReadOnlyList<OutlineHeading> Headings(string? markdown)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var list = new List<OutlineHeading>();
        foreach (var h in GuideMarkdown.Headings(markdown))
        {
            var slug = GuideSlug.Of(h.Text);
            var count = seen[slug] = seen.GetValueOrDefault(slug) + 1;
            list.Add(new OutlineHeading(h.Text, count == 1 ? slug : $"{slug}-{count}", h.Level));
        }
        return list;
    }

    public static IEnumerable<OutlineNode> Flatten(IEnumerable<OutlineNode> nodes) =>
        nodes.SelectMany(n => n.SelfAndDescendants());
}
