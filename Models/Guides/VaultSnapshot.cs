namespace Cogas.Models.Guides;

/// <summary>Everything a scan of the vault found, damaged files included.</summary>
public sealed class VaultSnapshot
{
    public List<VaultGame> Games { get; } = new();

    /// <summary>Game folders whose game.piml could not be read.</summary>
    public List<DamagedFile> Damaged { get; } = new();

    public IEnumerable<VaultGuide> Guides => Games.SelectMany(g => g.Guides);
}

/// <summary>A file that failed to parse; the rest of the vault is still listed.</summary>
public sealed record DamagedFile(string Folder, string File, int? Line, string Message)
{
    public string Name => Path.GetFileName(Folder);
}

public sealed class VaultGame
{
    public required string Folder { get; set; }
    public required GameId Id { get; set; }
    public required string Title { get; set; }
    public List<StoreListing> Stores { get; set; } = new();
    public List<VaultGuide> Guides { get; } = new();
    public List<DamagedFile> Damaged { get; } = new();
}

public sealed class VaultGuide
{
    public required string Folder { get; set; }
    public required Guid Id { get; init; }
    public required string Title { get; set; }
    public string? Summary { get; set; }
    public string Language { get; set; } = "en";
    public GuideAuthor Author { get; set; } = new("");
    public DateTime Created { get; set; }
    public DateTime Updated { get; set; }
    public int Revision { get; set; } = 1;
    public PlayedOn PlayedOn { get; set; } = new();
    public List<GuideEntry> Entries { get; set; } = new();
    public List<MediaItem> Media { get; set; } = new();

    /// <summary>Someone else's guide, downloaded from the site into community/. Read, never written.</summary>
    public bool IsCommunity { get; set; }

    /// <summary>Null until the guide has been published.</summary>
    public GuideOrigin? Origin { get; set; }

    /// <summary>Never published, or edited since: there is something the site does not have.</summary>
    public bool HasUnpublishedChanges => Origin == null || Revision > Origin.PublishedRevision;

    /// <summary>The game this guide sits under; set by the scan.</summary>
    public VaultGame? Game { get; set; }

    public string IdText => Id.ToString("D");

    public IEnumerable<GuideEntry> AllEntries => Entries.SelectMany(e => e.SelfAndDescendants());

    public GuideEntry? Find(string entryId) => AllEntries.FirstOrDefault(e => e.Id == entryId);

    /// <summary>The entry that holds <paramref name="entry"/>, or null at the top level.</summary>
    public GuideEntry? ParentOf(GuideEntry entry) =>
        AllEntries.FirstOrDefault(e => e.Children.Contains(entry));

    public List<GuideEntry> SiblingsOf(GuideEntry entry) => ParentOf(entry)?.Children ?? Entries;

    public int DepthOf(GuideEntry entry)
    {
        var depth = 1;
        for (var p = ParentOf(entry); p != null; p = ParentOf(p)) depth++;
        return depth;
    }

    /// <summary>An id no entry in this guide uses yet: e1, e2, …</summary>
    public string NewEntryId()
    {
        var used = AllEntries.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        for (var n = used.Count + 1; ; n++)
            if (!used.Contains("e" + n)) return "e" + n;
    }
}

/// <summary>An image after processing, ready to be stored under media/.</summary>
public sealed record ProcessedImage(byte[] Bytes, string Mime, string Extension, int Width, int Height, string Sha256)
{
    /// <summary>First 12 hex of the hash plus the extension, so one picture is stored once.</summary>
    public string FileName => Sha256[..12] + Extension;
}
