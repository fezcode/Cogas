namespace Cogas.Models.Guides;

/// <summary>
/// What one release accepts (format section 4). Every limit is read from here, so a
/// later profile is one new instance, not a hunt through the code.
/// </summary>
public sealed record GuideProfile
{
    public required string Name { get; init; }
    public required int MaxWidth { get; init; }
    public required int MaxHeight { get; init; }
    public required int MaxFileBytes { get; init; }
    public required int MaxMediaItems { get; init; }
    public required int MaxEntries { get; init; }
    public required int MaxDepth { get; init; }
    public required IReadOnlyList<string> Mimes { get; init; }

    public static GuideProfile V1 { get; } = new()
    {
        Name = "v1",
        MaxWidth = 1280,
        MaxHeight = 720,
        MaxFileBytes = 1_048_576,
        MaxMediaItems = 200,
        MaxEntries = 300,
        MaxDepth = 4,
        Mimes = new[] { "image/webp", "image/jpeg" },
    };
}
