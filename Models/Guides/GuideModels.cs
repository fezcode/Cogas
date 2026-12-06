namespace Cogas.Models.Guides;

public sealed record GuideAuthor(string Name, string? Id = null);

/// <summary>One store's listing of a game, as game.piml records it.</summary>
public sealed record StoreListing(string Store, string Id, string? Title)
{
    public string Key => Store + ":" + Id;
}

/// <summary>Where the author was playing. Context for a reader, never identity.</summary>
public sealed record PlayedOn(string? Store = null, string? StoreId = null, string? Edition = null, string? GameVersion = null)
{
    public bool IsEmpty => Store == null && StoreId == null && Edition == null && GameVersion == null;
}

/// <summary>
/// Where a guide was published (format section 6). Cogas's own bookkeeping, written
/// only from what the site answered. <paramref name="Unpublished"/> is set while the
/// author has it taken down.
/// </summary>
public sealed record GuideOrigin(string Site, string Url, int PublishedRevision, DateTime Published, bool Unpublished = false);

/// <summary>One stuck point: a title, an optional Markdown file, and child entries.</summary>
public sealed class GuideEntry
{
    public required string Id { get; set; }
    public required string Title { get; set; }

    /// <summary>Path under the guide folder, or null for a pure section heading.</summary>
    public string? File { get; set; }
    public bool Spoiler { get; set; }
    public List<string> Tags { get; set; } = new();
    public List<GuideEntry> Children { get; set; } = new();

    public IEnumerable<GuideEntry> SelfAndDescendants()
    {
        yield return this;
        foreach (var child in Children)
        foreach (var e in child.SelfAndDescendants())
            yield return e;
    }
}

public sealed record MediaItem
{
    public required string Id { get; init; }
    public required string Kind { get; init; }
    public required string File { get; init; }
    public required string Mime { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public long Bytes { get; init; }
    public string Sha256 { get; init; } = "";
    public string? Alt { get; init; }
    public string? Source { get; init; }

    public bool IsImage => Kind == "image";
}
