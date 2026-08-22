using Cogas.Models;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class MergeTests
{
    static GameEntry Entry(GameSource source, string id, string title, bool installed, string? cover = null) => new()
    {
        Source = source,
        SourceId = id,
        Title = title,
        Installed = installed,
        CoverUrl = cover,
    };

    [Fact]
    public void NormalizerStripsMarksAndArticles()
    {
        Assert.Equal(
            TitleNormalizer.Normalize("The Witcher® 3: Wild Hunt"),
            TitleNormalizer.Normalize("witcher 3 - wild hunt"));
        Assert.NotEqual(
            TitleNormalizer.Normalize("The Witcher 3"),
            TitleNormalizer.Normalize("The Witcher 2"));
    }

    [Fact]
    public void MergesSameGameAcrossPlatforms()
    {
        var merged = LibraryService.Merge(new[]
        {
            Entry(GameSource.Steam, "292030", "The Witcher® 3: Wild Hunt", installed: true),
            Entry(GameSource.Gog, "1207664663", "The Witcher 3: Wild Hunt", installed: false, cover: "https://img"),
            Entry(GameSource.Epic, "fortnite", "Fortnite", installed: false),
        });

        Assert.Equal(2, merged.Count);
        var witcher = merged.Single(m => m.Title.Contains("Witcher"));
        Assert.True(witcher.Installed);
        Assert.Equal(2, witcher.Entries.Count);
        Assert.Equal(GameSource.Steam, witcher.Entries[0].Source); // installed first
        Assert.Equal("https://img", witcher.CoverUrl);             // cover donated by GOG entry
    }

    [Fact]
    public void DedupesSameKeyPreferringInstalled()
    {
        var merged = LibraryService.Merge(new[]
        {
            Entry(GameSource.Steam, "620", "Portal 2", installed: false),
            Entry(GameSource.Steam, "620", "Portal 2", installed: true),
        });

        Assert.Single(merged);
        Assert.Single(merged[0].Entries);
        Assert.True(merged[0].Entries[0].Installed);
    }

    [Fact]
    public void LaunchableRequiresInstalledWithUri()
    {
        var item = new LibraryItem
        {
            Title = "X",
            Entries = new List<GameEntry>
            {
                Entry(GameSource.Ea, "x", "X", installed: true), // no LaunchUri
                Entry(GameSource.Steam, "1", "X", installed: false) with { LaunchUri = "steam://rungameid/1" },
            },
        };
        Assert.Null(item.Launchable);
    }
}
