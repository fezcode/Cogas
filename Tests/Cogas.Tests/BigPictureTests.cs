using Cogas.Models;
using Cogas.ViewModels;
using Xunit;

namespace Cogas.Tests;

/// <summary>A throwaway librarycache laid out however a test needs; never the real Steam folder.</summary>
public sealed class FakeLibraryCache : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "cogas-art-" + Guid.NewGuid().ToString("N"));

    public FakeLibraryCache() => Directory.CreateDirectory(Root);

    public string Touch(params string[] parts)
    {
        var path = Path.Combine(new[] { Root }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[] { 1 });
        return path;
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch { }
    }
}

public class SteamArtTests
{
    [Fact]
    public void FlatLayout()
    {
        using var c = new FakeLibraryCache();
        var hero = c.Touch("570_library_hero.jpg");
        var logo = c.Touch("570_logo.png");
        var cover = c.Touch("570_library_600x900.jpg");
        c.Touch("571_logo.png"); // another game's

        Assert.Equal(new HeroArt(hero, logo, cover), SteamArt.ResolveLocal(c.Root, "570"));
    }

    [Fact]
    public void PerAppFolder_AndHashedSubfolders_OneLevelDown()
    {
        using var c = new FakeLibraryCache();
        var hero = c.Touch("570", "9f8e7d6c", "library_hero.jpg");
        c.Touch("570", "0a1b2c3d", "deeper", "logo.png"); // two levels down: not looked at

        var cover = c.Touch("570", "b6cabe19", "library_600x900.jpg");

        var art = SteamArt.ResolveLocal(c.Root, "570");
        Assert.Equal(hero, art.Hero);
        Assert.Equal(cover, art.Cover);
        Assert.Null(art.Logo);
    }

    [Fact]
    public void PerAppFolder_WinsOverFlat_AndOneXOverTwoX()
    {
        using var c = new FakeLibraryCache();
        c.Touch("570_library_hero.jpg");
        c.Touch("570", "library_hero_2x.jpg");
        var oneX = c.Touch("570", "library_hero.jpg");
        Assert.Equal(oneX, SteamArt.ResolveLocal(c.Root, "570").Hero);
    }

    [Fact]
    public void Missing_FallsBackToTheCdn()
    {
        using var c = new FakeLibraryCache();
        var logo = c.Touch("570", "logo.png");
        var art = SteamArt.Resolve(c.Root, "570");
        Assert.Equal(SteamArt.HeroUrl("570"), art.Hero);
        Assert.Equal(logo, art.Logo);
        Assert.Null(art.Cover); // never a CDN guess: newer games keep theirs at hashed paths
        Assert.Equal(new HeroArt(SteamArt.HeroUrl("570"), SteamArt.LogoUrl("570"), null, SteamArt.HeaderUrl("570")), SteamArt.Resolve(null, "570"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData(@"..\570")]
    [InlineData("570/../..")]
    [InlineData("portal-2")]
    public void OnlyPlainAppIds_BecomePathsOrUrls(string id)
    {
        using var c = new FakeLibraryCache();
        c.Touch("570_logo.png");
        Assert.Equal(HeroArt.None, SteamArt.Resolve(c.Root, id));
    }
}

public class TileStripTests
{
    // 1280 wide, tiles 148 with 26 between, 72 in from each side.
    static readonly TileStrip Strip = new(148, 26, 1280, 72);

    [Fact]
    public void Positions()
    {
        Assert.Equal(72, Strip.X(0));
        Assert.Equal(72 + 174 * 3, Strip.X(3));
        Assert.Equal(0, Strip.ContentWidth(0));
        Assert.Equal(2 * 72 + 5 * 148 + 4 * 26, Strip.ContentWidth(5));
    }

    [Fact]
    public void AFewTiles_NeverScroll()
    {
        for (int i = 0; i < 5; i++) Assert.Equal(0, Strip.Follow(i, 0, 5));
        Assert.Equal(0, Strip.MaxOffset(5));
        Assert.Equal(0, Strip.Scroll(0, 500, 5));
    }

    [Fact]
    public void Following_KeepsTheFocusedTileInView_WithAPeekPastIt()
    {
        const int n = 30;
        double offset = 0;
        for (int i = 0; i < n; i++)
        {
            offset = Strip.Follow(i, offset, n);
            Assert.True(Strip.X(i) - offset >= 0, $"tile {i} off the left");
            Assert.True(Strip.X(i) + Strip.Tile - offset <= Strip.Viewport, $"tile {i} off the right");
            if (i < n - 1) Assert.True(Strip.X(i + 1) - offset < Strip.Viewport, $"no peek past {i}");
        }
        Assert.Equal(Strip.MaxOffset(n), offset);
        for (int i = n - 1; i >= 0; i--)
        {
            offset = Strip.Follow(i, offset, n);
            Assert.True(Strip.X(i) - offset >= 0);
        }
        Assert.Equal(0, offset);
    }

    [Fact]
    public void Following_DoesNotMove_WhenAlreadyInView()
    {
        double offset = Strip.Follow(12, 0, 30);
        Assert.Equal(offset, Strip.Follow(11, offset, 30));
    }

    [Fact]
    public void Scroll_IsClamped()
    {
        Assert.Equal(0, Strip.Scroll(10, -500, 30));
        Assert.Equal(Strip.MaxOffset(30), Strip.Scroll(0, 1e6, 30));
    }

    [Fact]
    public void VisibleCount() => Assert.Equal(6, Strip.VisibleCount);
}

public class TileFocusTests
{
    [Fact]
    public void Empty_FocusesNothing()
    {
        var f = new TileFocus(0);
        Assert.Equal(-1, f.Index);
        Assert.False(f.Move(1));
        Assert.False(f.End());
    }

    [Fact]
    public void StartIsClamped()
    {
        Assert.Equal(2, new TileFocus(3, start: 9).Index);
        Assert.Equal(0, new TileFocus(3, start: -1).Index);
    }

    [Fact]
    public void StopsAtTheEnds()
    {
        var f = new TileFocus(3);
        Assert.False(f.Move(-1));
        Assert.True(f.Move(1));
        Assert.True(f.Move(5));
        Assert.Equal(2, f.Index);
        Assert.False(f.Move(1));
    }

    [Fact]
    public void HomeEndSelect()
    {
        var f = new TileFocus(5);
        Assert.True(f.End());
        Assert.Equal(4, f.Index);
        Assert.True(f.Home());
        Assert.False(f.Select(0)); // already there
        Assert.False(f.Select(5));
        Assert.True(f.Select(3));
    }
}

public class BigPictureOrderTests
{
    static GameItemViewModel Game(string title, bool installed = true, DateTime? storePlayed = null) =>
        new(new LibraryItem
        {
            Title = title,
            Entries = new List<GameEntry>
            {
                new()
                {
                    Source = GameSource.Steam, SourceId = "1", Title = title, Installed = installed,
                    LaunchUri = "steam://rungameid/1", StoreLastPlayedUtc = storePlayed,
                },
            },
        });

    [Fact]
    public void OnlyLaunchable_RecentFirst_ThenByTitle()
    {
        var zelda = Game("Zelda");
        var alpha = Game("Alpha");
        var notInstalled = Game("Owned", installed: false);
        var storePlayed = Game("Store Played", storePlayed: DateTime.UtcNow.AddDays(-2));
        var cogasPlayed = Game("Cogas Played");
        cogasPlayed.LastPlayedUtc = DateTime.UtcNow.AddHours(-1);

        var order = LibraryViewModel.BigPictureOrder(new[] { zelda, notInstalled, alpha, storePlayed, cogasPlayed });

        Assert.Equal(new[] { "Cogas Played", "Store Played", "Alpha", "Zelda" }, order.Select(g => g.Title));
    }
}

public class HeroArtAppIdTests
{
    [Theory]
    [InlineData("https://store.steampowered.com/app/2062430/", "2062430")]
    [InlineData("https://store.steampowered.com/app/570", "570")]
    [InlineData("http://store.steampowered.com/app/620/Portal_2/", "620")]
    [InlineData("https://store.steampowered.com/app/620?snr=1", "620")]
    [InlineData("https://store.steampowered.com/sub/620/", null)]
    [InlineData("https://www.gog.com/game/witcher_3", null)]
    [InlineData("https://evil.example/store.steampowered.com/app/620/", null)]
    [InlineData(null, null)]
    public void FromStoreUrl(string? url, string? appId) =>
        Assert.Equal(appId, Cogas.Services.HeroArtService.AppIdFromStoreUrl(url));

    [Fact]
    public void OwnSteamIdWins()
    {
        var vm = new GameItemViewModel(new LibraryItem
        {
            Title = "Portal 2",
            Entries = new List<GameEntry> { new() { Source = GameSource.Steam, SourceId = "620", Title = "Portal 2" } },
        });
        Assert.Equal("620", Cogas.Services.HeroArtService.AppIdFor(vm));
    }
}

public class BigPictureShelfTests
{
    static GameItemViewModel Game(string title, GameSource source, DateTime? played = null) =>
        new(new LibraryItem
        {
            Title = title,
            Entries = new List<GameEntry>
            {
                new()
                {
                    Source = source, SourceId = title, Title = title, Installed = true,
                    LaunchUri = "x://" + title, StoreLastPlayedUtc = played,
                },
            },
        });

    [Fact]
    public void AllComesFirst_ThenRecent_Stores_Collections()
    {
        var a = Game("A", GameSource.Steam, DateTime.UtcNow);
        var b = Game("B", GameSource.Steam);
        var c = Game("C", GameSource.Epic);
        b.CollectionIds.Add(7);
        var games = new[] { a, b, c };

        var shelves = BigPictureShelf.Build(games, new[] { (7L, "Favourites"), (8L, "Empty") });

        Assert.Equal(new[] { "All", "Recently played", "Steam", "Epic", "Favourites" }, shelves.Select(s => s.Name));
        Assert.Equal(new[] { a }, shelves[1].Games);
        Assert.Equal(new[] { a, b }, shelves[2].Games);
        Assert.Equal(new[] { b }, shelves[4].Games);
    }

    [Fact]
    public void TabsThatRepeatAll_AreLeftOut()
    {
        var games = new[] { Game("A", GameSource.Steam, DateTime.UtcNow), Game("B", GameSource.Steam, DateTime.UtcNow) };
        var shelves = BigPictureShelf.Build(games, Array.Empty<(long, string)>());
        Assert.Equal(new[] { "All" }, shelves.Select(s => s.Name));
    }

    [Fact]
    public void Empty_IsJustAll() =>
        Assert.Single(BigPictureShelf.Build(Array.Empty<GameItemViewModel>(), Array.Empty<(long, string)>()));
}

public class MsStoreArtTests
{
    static string Catalog(params (string Purpose, int W, int H, string Uri)[] images) =>
        "{\"Products\":[{\"LocalizedProperties\":[{\"Images\":[" +
        string.Join(",", images.Select(i =>
            $"{{\"ImagePurpose\":\"{i.Purpose}\",\"Width\":{i.W},\"Height\":{i.H},\"Uri\":\"{i.Uri}\"}}")) +
        "]}]}]}";

    [Fact]
    public void KeyArt_IsTheLargestSuperHero()
    {
        var art = Cogas.Services.MsStoreCatalog.ParseArt(Catalog(
            ("SuperHeroArt", 1920, 1080, "//img/small"),
            ("SuperHeroArt", 3840, 2160, "//img/big"),
            ("Hero", 1000, 800, "//img/hero"),
            ("Logo", 300, 300, "//img/logo")));
        Assert.Equal("https://img/big", art.KeyArt);
        Assert.Equal("https://img/hero", art.Fallback);
    }

    [Fact]
    public void OldStoreApps_FallBackToAWideHeroOrScreenshot()
    {
        var art = Cogas.Services.MsStoreCatalog.ParseArt(Catalog(
            ("Hero", 358, 173, "//img/tiny"),
            ("Hero", 358, 358, "//img/square"),
            ("Screenshot", 1366, 768, "//img/shot")));
        Assert.Null(art.KeyArt);
        Assert.Equal("https://img/shot", art.Fallback);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"Products\":[]}")]
    [InlineData("not json")]
    public void Nonsense_IsNothing(string json) =>
        Assert.Equal(Cogas.Services.MsStoreArt.None, Cogas.Services.MsStoreCatalog.ParseArt(json));
}

public class ExeIconTintTests
{
    [Fact]
    public void SaturatedPixels_OutweighGrey()
    {
        // 60 grey pixels, 40 pure red, all opaque (BGRA).
        var px = Enumerable.Repeat(new byte[] { 128, 128, 128, 255 }, 60)
            .Concat(Enumerable.Repeat(new byte[] { 0, 0, 255, 255 }, 40))
            .SelectMany(b => b).ToArray();
        var c = Cogas.Services.ExeIcon.Tint(px);
        Assert.True(c.R > c.G + 60, c.ToString());
    }

    [Fact]
    public void Transparent_GetsTheDefaultSlate() =>
        Assert.Equal(Avalonia.Media.Color.FromRgb(0x2A, 0x33, 0x45), Cogas.Services.ExeIcon.Tint(new byte[16]));
}

public class ExeIconReadTests
{
    static readonly string[] Exes =
    {
        @"C:\Windows\explorer.exe",
        @"C:\Windows\regedit.exe",
        @"C:\Windows\System32\notepad.exe",
        @"C:\Windows\System32\mspaint.exe",
        @"D:\Games\Blizzard\Warcraft III\_retail_\x86_64\Warcraft III.exe",
        "D:/Games/Ubisoft/WatchDogs2/WATCH_DOGS2/bin/WatchDogs2.exe",
    };

    static string[] Present => Exes.Where(File.Exists).ToArray();

    [Fact]
    public void ManyAtOnce_AllComeBackLarge()
    {
        var exes = Present;
        if (exes.Length == 0) return;
        // Four rounds of every exe, all in parallel, the way a row of tiles asks.
        var results = Enumerable.Range(0, 4).SelectMany(_ => exes)
            .AsParallel().WithDegreeOfParallelism(8)
            .Select(e => (Exe: e, Icon: Cogas.Services.ExeIcon.ReadPixels(e)))
            .ToList();
        foreach (var (exe, icon) in results)
        {
            Assert.True(icon != null, $"no icon for {exe}");
            Assert.True(icon!.Width >= 48, $"{exe}: {icon.Width}px");
        }
    }

    [Fact]
    public void ForwardSlashes_AreFine()
    {
        var exe = Present.FirstOrDefault();
        if (exe == null) return;
        Assert.NotNull(Cogas.Services.ExeIcon.ReadPixels(exe.Replace(Path.DirectorySeparatorChar, '/')));
    }

    [Fact]
    public void Missing_IsNull() =>
        Assert.Null(Cogas.Services.ExeIcon.ReadPixels(@"C:\nope\missing.exe"));
}
