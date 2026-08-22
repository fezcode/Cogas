using Cogas.Models;
using Cogas.Providers;
using Xunit;

namespace Cogas.Tests;

public class ProviderTests
{
    [Theory]
    [InlineData("Overwatch 2", "Pro")]
    [InlineData("World of Warcraft", "WoW")]
    [InlineData("Diablo IV", "Fen")]
    [InlineData("Diablo III", "D3")]
    [InlineData("StarCraft II", "S2")]
    [InlineData("StarCraft Remastered", "S1")]
    [InlineData("Some Unknown Game", null)]
    public void BattleNetProductCodes(string displayName, string? expected) =>
        Assert.Equal(expected, BattleNetProvider.ProductCodeFor(displayName));

    [Fact]
    public void EaContentIdParsesFromInstallerData()
    {
        const string xml = """
            <?xml version="1.0"?>
            <DiPManifest>
              <contentIDs>
                <contentID>1026023</contentID>
                <contentID>1026024</contentID>
              </contentIDs>
            </DiPManifest>
            """;
        Assert.Equal("1026023", EaProvider.ParseContentId(xml));
        Assert.Null(EaProvider.ParseContentId("<nothing/>"));
    }

    [Fact]
    public async Task GogScanReadsRegistryAndSkipsDlc()
    {
        var reg = new FakeRegistry();
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\1207664663"] = new()
        {
            ["gameName"] = "The Witcher 3: Wild Hunt",
            ["path"] = @"D:\GOG\Witcher3",
            ["exe"] = @"D:\GOG\Witcher3\bin\x64\witcher3.exe",
        };
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\999"] = new()
        {
            ["gameName"] = "Witcher 3 DLC",
            ["dependsOn"] = "1207664663",
        };

        var games = await new GogProvider(reg).ScanInstalledAsync();

        var game = Assert.Single(games);
        Assert.Equal("1207664663", game.SourceId);
        Assert.Equal(GameSource.Gog, game.Source);
        Assert.True(game.Installed);
    }

    [Fact]
    public async Task UbisoftScanUsesUninstallDisplayName()
    {
        var reg = new FakeRegistry();
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs\635"] = new()
        {
            ["InstallDir"] = @"D:/Ubi/ACValhalla/",
        };
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install 635"] = new()
        {
            ["DisplayName"] = "Assassin's Creed Valhalla",
        };

        var games = await new UbisoftProvider(reg).ScanInstalledAsync();

        var game = Assert.Single(games);
        Assert.Equal("Assassin's Creed Valhalla", game.Title);
        Assert.Equal("uplay://launch/635/0", game.LaunchUri);
    }

    [Fact]
    public async Task BattleNetScanFiltersByPublisherAndSkipsClient()
    {
        var reg = new FakeRegistry();
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Overwatch"] = new()
        {
            ["DisplayName"] = "Overwatch 2",
            ["Publisher"] = "Blizzard Entertainment",
            ["InstallLocation"] = @"D:\Games\Overwatch",
        };
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Battle.net"] = new()
        {
            ["DisplayName"] = "Battle.net",
            ["Publisher"] = "Blizzard Entertainment",
        };
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\SomeApp"] = new()
        {
            ["DisplayName"] = "Some App",
            ["Publisher"] = "Someone Else",
        };

        var games = await new BattleNetProvider(reg).ScanInstalledAsync();

        var game = Assert.Single(games);
        Assert.Equal("Overwatch 2", game.Title);
    }

    [Fact]
    public async Task EaScanSkipsClientsAndAnticheat()
    {
        var reg = new FakeRegistry();
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{ea1}"] = new()
        {
            ["DisplayName"] = "It Takes Two",
            ["Publisher"] = "Electronic Arts",
            ["InstallLocation"] = @"Q:\definitely\missing\path",
        };
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{ea2}"] = new()
        {
            ["DisplayName"] = "EA app",
            ["Publisher"] = "Electronic Arts",
        };
        reg.Keys[@"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\{ea3}"] = new()
        {
            ["DisplayName"] = "EA AntiCheat",
            ["Publisher"] = "Electronic Arts",
        };

        var games = await new EaProvider(reg).ScanInstalledAsync();

        var game = Assert.Single(games);
        Assert.Equal("It Takes Two", game.Title);
        Assert.Null(game.LaunchUri); // no installerdata.xml -> no launch route
    }
}
