namespace Cogas.Models.Guides;

/// <summary>
/// Every loaded guide together with its entry text: what links, backlinks, the index
/// and search are worked out from. Bodies are read once and kept until invalidated.
/// </summary>
public sealed class GuideLibrary
{
    readonly Func<VaultGuide, GuideEntry, string> _read;
    readonly Dictionary<(Guid, string), string> _bodies = new();
    readonly Dictionary<(Guid, string), IReadOnlyList<OutlineHeading>> _headings = new();
    readonly Dictionary<Guid, VaultGuide> _byId = new();

    public GuideLibrary(IEnumerable<VaultGuide> guides, Func<VaultGuide, GuideEntry, string> read)
    {
        Guides = guides.ToList();
        _read = read;
        foreach (var g in Guides) _byId.TryAdd(g.Id, g);
    }

    public static GuideLibrary Empty { get; } = new(Array.Empty<VaultGuide>(), (_, _) => "");

    public IReadOnlyList<VaultGuide> Guides { get; }

    public VaultGuide? Guide(Guid id) => _byId.GetValueOrDefault(id);

    public string Body(VaultGuide guide, GuideEntry entry)
    {
        var key = (guide.Id, entry.Id);
        if (!_bodies.TryGetValue(key, out var body))
            _bodies[key] = body = _read(guide, entry) ?? "";
        return body;
    }

    public IReadOnlyList<OutlineHeading> Headings(VaultGuide guide, GuideEntry entry)
    {
        var key = (guide.Id, entry.Id);
        if (!_headings.TryGetValue(key, out var headings))
            _headings[key] = headings = GuideOutline.Headings(Body(guide, entry));
        return headings;
    }

    /// <summary>Replaces an entry's text after an edit, without going back to disk.</summary>
    public void SetBody(VaultGuide guide, GuideEntry entry, string markdown)
    {
        _bodies[(guide.Id, entry.Id)] = markdown;
        _headings.Remove((guide.Id, entry.Id));
    }

    public IEnumerable<VaultGuide> InScope(GuideScope scope, VaultGuide? current) => scope switch
    {
        GuideScope.Guide => current == null ? Enumerable.Empty<VaultGuide>() : Guides.Where(g => g.Id == current.Id),
        GuideScope.Game => current?.Game == null
            ? Enumerable.Empty<VaultGuide>()
            : Guides.Where(g => g.Game?.Id == current.Game.Id),
        _ => Guides,
    };
}

public enum GuideScope
{
    Guide,
    Game,
    Vault,
}
