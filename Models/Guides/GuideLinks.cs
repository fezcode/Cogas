namespace Cogas.Models.Guides;

/// <summary>A parsed <c>guide:</c> target (format 3.5).</summary>
public sealed record GuideLink(Guid? GuideId, string? EntryId, string? Anchor, bool IsIndexMark = false)
{
    public const string Scheme = "guide:";
    public const string IndexMark = "guide:@index";

    public static bool IsGuideTarget(string? target) =>
        target != null && target.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase);

    /// <summary>Null when the text is not a well-formed guide: target.</summary>
    public static GuideLink? Parse(string? target)
    {
        if (!IsGuideTarget(target)) return null;
        var rest = target![Scheme.Length..];
        if (rest == "@index") return new GuideLink(null, null, null, true);

        string? anchor = null;
        var hash = rest.IndexOf('#');
        if (hash >= 0)
        {
            anchor = rest[(hash + 1)..];
            rest = rest[..hash];
            if (anchor.Length == 0) return null;
        }

        Guid? guideId = null;
        var slash = rest.IndexOf('/');
        if (slash >= 0)
        {
            if (!Guid.TryParseExact(rest[..slash], "D", out var g)) return null;
            guideId = g;
            rest = rest[(slash + 1)..];
        }

        string? entryId = null;
        if (rest.Length > 0)
        {
            if (!GuideSlug.IsEntryId(rest)) return null;
            entryId = rest;
        }

        if (entryId == null && (anchor != null || guideId == null)) return null;
        return new GuideLink(guideId, entryId, anchor);
    }

    /// <summary>The target to write for a link from <paramref name="from"/> to somewhere in <paramref name="to"/>.</summary>
    public static string To(VaultGuide from, VaultGuide to, GuideEntry? entry, string? anchor = null)
    {
        var target = Scheme;
        if (to.Id != from.Id || entry == null) target += to.IdText + "/";
        if (entry != null) target += entry.Id;
        if (entry != null && !string.IsNullOrEmpty(anchor)) target += "#" + anchor;
        return target;
    }
}

public sealed record LinkTarget(VaultGuide Guide, GuideEntry? Entry, string? Anchor);

public sealed record LinkSource(VaultGuide Guide, GuideEntry Entry);

public sealed record BrokenLink(GuideEntry Entry, string Target, string Text);

public static class GuideLinks
{
    /// <summary>Where a link leads, or null when the guide, entry or heading is not there.</summary>
    public static LinkTarget? Resolve(GuideLink link, VaultGuide from, GuideLibrary library)
    {
        if (link.IsIndexMark) return null;
        var guide = link.GuideId == null ? from : library.Guide(link.GuideId.Value);
        if (guide == null) return null;
        if (link.EntryId == null) return new LinkTarget(guide, null, null);

        var entry = guide.Find(link.EntryId);
        if (entry == null) return null;
        if (link.Anchor != null && library.Headings(guide, entry).All(h => h.Anchor != link.Anchor)) return null;
        return new LinkTarget(guide, entry, link.Anchor);
    }

    public static LinkTarget? Resolve(string target, VaultGuide from, GuideLibrary library) =>
        GuideLink.Parse(target) is { } link ? Resolve(link, from, library) : null;

    /// <summary>
    /// Which entries refer to each place. The key is the guide and the entry id, with
    /// "" for a link to a guide as a whole. An entry linking to itself is not listed.
    /// </summary>
    public static ILookup<(Guid Guide, string Entry), LinkSource> Backlinks(GuideLibrary library)
    {
        var pairs = new List<((Guid, string) Key, LinkSource Source)>();
        foreach (var guide in library.Guides)
        foreach (var entry in guide.AllEntries)
        {
            var seen = new HashSet<(Guid, string)>();
            foreach (var link in GuideMarkdown.Links(library.Body(guide, entry)))
            {
                if (link.IsImage || Resolve(link.Target, guide, library) is not { } target) continue;
                var key = (target.Guide.Id, target.Entry?.Id ?? "");
                if (key == (guide.Id, entry.Id) || !seen.Add(key)) continue;
                pairs.Add((key, new LinkSource(guide, entry)));
            }
        }
        return pairs.ToLookup(p => p.Key, p => p.Source);
    }

    /// <summary>The guide: links in a guide that lead nowhere, for the editor to list.</summary>
    public static List<BrokenLink> Broken(VaultGuide guide, GuideLibrary library)
    {
        var broken = new List<BrokenLink>();
        foreach (var entry in guide.AllEntries)
        foreach (var link in GuideMarkdown.Links(library.Body(guide, entry)))
        {
            if (link.IsImage || !GuideLink.IsGuideTarget(link.Target)) continue;
            var parsed = GuideLink.Parse(link.Target);
            if (parsed is { IsIndexMark: true }) continue;
            if (parsed == null || Resolve(parsed, guide, library) == null)
                broken.Add(new BrokenLink(entry, link.Target, link.Text));
        }
        return broken;
    }
}
