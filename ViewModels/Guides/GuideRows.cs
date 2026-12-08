using System.Globalization;
using Avalonia;
using Cogas.Models;
using Cogas.Models.Guides;
using ReactiveUI;

namespace Cogas.ViewModels.Guides;

/// <summary>A place in the vault a reader can be taken to.</summary>
public sealed record GuideLocation(Guid Guide, string? EntryId = null, string? Anchor = null);

public sealed class GameRow : ViewModelBase
{
    public required string Title { get; init; }

    /// <summary>The game's folder in the vault; null for a library game with no guides yet.</summary>
    public VaultGame? Game { get; init; }
    public LibraryItem? Item { get; init; }
    public int Count { get; init; }
    public bool IsRunning { get; init; }
    public DateTime LastEdited { get; init; }

    public string CountText => Count == 0 ? "" : Count.ToString(CultureInfo.InvariantCulture);
    public string? Note => IsRunning ? "Now playing" : null;
    public string Key => Game?.Id.Value ?? "item:" + Title;
}

public sealed class GuideRow
{
    public VaultGuide? Guide { get; init; }
    public DamagedFile? Damaged { get; init; }

    public bool IsDamaged => Damaged != null;
    public string Title => Guide?.Title ?? Damaged?.Name ?? "";
    public string? Summary => Guide?.Summary;
    public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);

    public string Detail
    {
        get
        {
            if (Damaged != null)
                return Damaged.Line is { } line
                    ? $"Cannot be read. {Damaged.File}, line {line}: {Damaged.Message}"
                    : $"Cannot be read. {Damaged.File}: {Damaged.Message}";
            var count = Guide!.AllEntries.Count();
            if (Guide.IsCommunity)
                return $"by {(Guide.Author.Name.Length > 0 ? Guide.Author.Name : "someone else")}, from the site, {count} {(count == 1 ? "entry" : "entries")}";
            return $"{count} {(count == 1 ? "entry" : "entries")}, edited {GuideText.Day(Guide.Updated)}";
        }
    }
}

public sealed class OutlineRow : ViewModelBase
{
    public required OutlineNode Node { get; init; }
    public OutlineRow? Parent { get; init; }

    public GuideEntry Entry => Node.Entry;
    public string Number => Node.Number;
    public int Depth => Node.Depth;
    public Thickness Indent => new((Depth - 1) * 16, 0, 0, 0);
    public bool HasChildren => Node.Children.Count > 0;
    public bool IsSpoiler => Entry.Spoiler;

    string _title = "";
    public string Title { get => _title; set => this.RaiseAndSetIfChanged(ref _title, value); }

    bool _isCurrent;
    public bool IsCurrent { get => _isCurrent; set => this.RaiseAndSetIfChanged(ref _isCurrent, value); }

    bool _isExpanded = true;
    public bool IsExpanded { get => _isExpanded; set => this.RaiseAndSetIfChanged(ref _isExpanded, value); }

    bool _isShown = true;
    public bool IsShown { get => _isShown; set => this.RaiseAndSetIfChanged(ref _isShown, value); }
}

/// <summary>One entry as the reader draws it.</summary>
public sealed class SectionRow : ViewModelBase
{
    public required string EntryId { get; init; }
    public required string Number { get; init; }
    public required string Title { get; init; }
    public required string Markdown { get; init; }
    public required string Folder { get; init; }
    public int Depth { get; init; } = 1;
    public bool Spoiler { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();

    /// <summary>For an entry that is only a heading: what sits under it.</summary>
    public IReadOnlyList<PlaceRow> Children { get; init; } = Array.Empty<PlaceRow>();

    public bool HasTags => Tags.Count > 0;
    public bool HasChildren => Children.Count > 0;
    public bool IsEmpty => string.IsNullOrWhiteSpace(Markdown) && Children.Count == 0;
    public bool IsTopLevel => Depth == 1;

    bool _revealed;
    public bool Revealed
    {
        get => _revealed;
        set
        {
            this.RaiseAndSetIfChanged(ref _revealed, value);
            this.RaisePropertyChanged(nameof(ShowBody));
            this.RaisePropertyChanged(nameof(ShowSpoilerGate));
        }
    }

    public bool ShowBody => !Spoiler || Revealed;
    public bool ShowSpoilerGate => Spoiler && !Revealed;

    public void Reveal() => Revealed = true;
}

public sealed record PlaceRow(string Label, string? Detail, GuideLocation Location)
{
    public bool HasDetail => !string.IsNullOrEmpty(Detail);
}

public sealed record IndexTermRow(string Term, IReadOnlyList<PlaceRow> Places);

public sealed record IndexGroupRow(string Letter, IReadOnlyList<IndexTermRow> Terms);

public sealed record HitRow(string Title, string? Where, string Snippet, GuideLocation Location)
{
    public bool HasWhere => !string.IsNullOrEmpty(Where);
    public bool HasSnippet => !string.IsNullOrEmpty(Snippet);
}

public sealed record LinkChoice(string Label, string? Detail, string Target, Thickness Indent);

public sealed record MediaRow(MediaItem Item, string? Path, string Markdown)
{
    public string Label => string.IsNullOrWhiteSpace(Item.Alt) ? System.IO.Path.GetFileName(Item.File) : Item.Alt!;
    public string Size => $"{Item.Width} x {Item.Height}, {Math.Max(1, Item.Bytes / 1024)} KB";
}

public sealed record BrokenLinkRow(string Text, string Target, string EntryTitle, GuideLocation Location);

public sealed record ListingChoice(StoreListing Listing)
{
    public string Label => string.IsNullOrWhiteSpace(Listing.Title)
        ? StoreKeys.Display(Listing.Store)
        : $"{StoreKeys.Display(Listing.Store)}: {Listing.Title}";
}

public static class GuideText
{
    public static string Day(DateTime utc) =>
        utc == DateTime.MinValue ? "at an unknown time" : utc.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}

/// <summary>A guide the site has for the selected game, and what can be done with it here.</summary>
public sealed class SiteGuideRow
{
    public SiteGuideRow(Cogas.Services.Guides.SiteGuideSummary guide, string action)
    {
        Guide = guide;
        Action = action;
    }

    public Cogas.Services.Guides.SiteGuideSummary Guide { get; }

    /// <summary>Get, Update or Open.</summary>
    public string Action { get; }

    public string Title => Guide.Title;
    public string? Summary => Guide.Summary;
    public bool HasSummary => !string.IsNullOrWhiteSpace(Summary);

    public string Detail
    {
        get
        {
            var by = Guide.Author.Length > 0 ? "by " + Guide.Author : "";
            var rating = Guide.RatingCount > 0
                ? $"{Guide.RatingAverage.ToString("0.#", CultureInfo.InvariantCulture)} of 5 from {Guide.RatingCount} {(Guide.RatingCount == 1 ? "review" : "reviews")}"
                : "";
            var updated = "updated " + GuideText.Day(Guide.Updated);
            return string.Join(", ", new[] { by, rating, updated }.Where(p => p.Length > 0));
        }
    }
}
