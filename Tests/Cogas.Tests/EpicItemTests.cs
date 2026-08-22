using Cogas.Providers;
using Xunit;

namespace Cogas.Tests;

public class EpicItemTests
{
    const string GameItem = """
        {
            "FormatVersion": 0,
            "bIsIncompleteInstall": false,
            "AppVersionString": "1.0",
            "LaunchExecutable": "game.exe",
            "DisplayName": "Alan Wake 2",
            "InstallLocation": "D:\\Epic\\AlanWake2",
            "InstallSize": 91234567890,
            "AppName": "c4763f92",
            "CatalogNamespace": "abc123ns",
            "CatalogItemId": "item456",
            "MainGameAppName": "c4763f92",
            "AppCategories": ["public", "games", "applications"]
        }
        """;

    const string DlcItem = """
        {
            "DisplayName": "Some DLC Pack",
            "AppName": "dlc001",
            "MainGameAppName": "basegame99",
            "CatalogNamespace": "ns",
            "CatalogItemId": "id",
            "AppCategories": ["public", "addons"]
        }
        """;

    [Fact]
    public void ParsesInstalledGame()
    {
        var entry = EpicProvider.ParseItem(GameItem);
        Assert.NotNull(entry);
        Assert.Equal("c4763f92", entry!.SourceId);
        Assert.Equal("Alan Wake 2", entry.Title);
        Assert.True(entry.Installed);
        Assert.Equal(@"D:\Epic\AlanWake2", entry.InstallDir);
        Assert.Equal(91234567890, entry.SizeBytes);
        Assert.Contains("abc123ns%3Aitem456%3Ac4763f92", entry.LaunchUri);
    }

    [Fact]
    public void SkipsDlc() => Assert.Null(EpicProvider.ParseItem(DlcItem));

    [Fact]
    public void SkipsIncompleteInstalls()
    {
        const string item = """
            {
                "DisplayName": "Half Downloaded",
                "AppName": "half1",
                "bIsIncompleteInstall": true
            }
            """;
        Assert.Null(EpicProvider.ParseItem(item));
    }
}
