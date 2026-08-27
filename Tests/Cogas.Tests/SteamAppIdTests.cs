using Cogas.Models;
using Cogas.ViewModels;
using Xunit;

namespace Cogas.Tests;

/// <summary>
/// The drawer only fetches a Steam store page for a real numeric appid: a
/// title-derived id would fetch — and then cache — the wrong game's page.
/// </summary>
public class SteamAppIdTests
{
    static GameItemViewModel Vm(params GameEntry[] entries) =>
        new(new LibraryItem { Title = entries[0].Title, Entries = new List<GameEntry>(entries) });

    [Fact]
    public void NumericSteamIdIsUsed()
    {
        var vm = Vm(new GameEntry { Source = GameSource.Steam, SourceId = "620", Title = "Portal 2" });
        Assert.Equal("620", vm.SteamAppId);
    }

    [Fact]
    public void TitleDerivedSteamIdIsNot()
    {
        var vm = Vm(new GameEntry { Source = GameSource.Steam, SourceId = "portal-2", Title = "Portal 2" });
        Assert.Null(vm.SteamAppId);
    }

    [Fact]
    public void OtherStoresNeverProduceAnAppId()
    {
        // GOG ids are numeric too; they must not be mistaken for Steam appids.
        var vm = Vm(new GameEntry { Source = GameSource.Gog, SourceId = "1207658930", Title = "Portal 2" });
        Assert.Null(vm.SteamAppId);
    }

    [Fact]
    public void SteamEntryIsFoundBehindAnotherStores()
    {
        var vm = Vm(
            new GameEntry { Source = GameSource.Gog, SourceId = "1207658930", Title = "Portal 2" },
            new GameEntry { Source = GameSource.Steam, SourceId = "620", Title = "Portal 2" });
        Assert.Equal("620", vm.SteamAppId);
    }
}
