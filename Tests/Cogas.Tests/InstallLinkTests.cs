using Cogas.Models;
using Xunit;

namespace Cogas.Tests;

public class InstallLinkTests
{
    static GameEntry Steam(string appId, bool installed = false) => new()
    {
        Source = GameSource.Steam,
        SourceId = appId,
        Title = "Portal 2",
        Installed = installed,
    };

    [Fact]
    public void SteamAppIdGetsInstallAndUninstallUris()
    {
        var e = Steam("620");
        Assert.Equal("steam://install/620", StoreLinks.InstallUriFor(e));
        Assert.Equal("steam://uninstall/620", StoreLinks.UninstallUriFor(e));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-appid")]
    [InlineData("620x")]
    public void NonNumericSteamIdsGetNothing(string sourceId)
    {
        // A title-derived id would build a URI that installs a different game.
        var e = Steam(sourceId);
        Assert.Null(StoreLinks.InstallUriFor(e));
        Assert.Null(StoreLinks.UninstallUriFor(e));
    }

    [Theory]
    [InlineData(GameSource.Gog)]
    [InlineData(GameSource.Epic)]
    [InlineData(GameSource.WindowsStore)]
    [InlineData(GameSource.Custom)]
    public void OtherPlatformsHaveNoInstallUri(GameSource source)
    {
        var e = new GameEntry { Source = source, SourceId = "123", Title = "X" };
        Assert.Null(StoreLinks.InstallUriFor(e));
        Assert.Null(StoreLinks.UninstallUriFor(e));
    }
}
