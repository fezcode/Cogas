using Cogas.Models;
using Cogas.ViewModels;
using Xunit;

namespace Cogas.Tests;

public class PadNavigatorTests
{
    static TimeSpan Ms(int ms) => TimeSpan.FromMilliseconds(ms);

    [Fact]
    public void AButton_ActsOncePerPress()
    {
        var pad = new PadNavigator();
        Assert.Equal(new[] { PadAction.Accept }, pad.Update(PadButton.A, 0, 0, Ms(0)));
        Assert.Empty(pad.Update(PadButton.A, 0, 0, Ms(500)));   // still held
        Assert.Empty(pad.Update(PadButton.None, 0, 0, Ms(600)));
        Assert.Equal(new[] { PadAction.Accept }, pad.Update(PadButton.A, 0, 0, Ms(700)));
    }

    [Fact]
    public void Buttons_MapToTheirMoves()
    {
        var pad = new PadNavigator();
        var all = pad.Update(PadButton.B | PadButton.X | PadButton.Y | PadButton.LeftShoulder | PadButton.RightShoulder, 0, 0, Ms(0));
        Assert.Equal(new[] { PadAction.Back, PadAction.Details, PadAction.Sort, PadAction.PrevShelf, PadAction.NextShelf }, all);
    }

    [Fact]
    public void HeldDirection_ActsAtOnce_ThenRepeatsAfterAPause_ThenFaster()
    {
        var pad = new PadNavigator();
        Assert.Equal(new[] { PadAction.Right }, pad.Update(PadButton.DPadRight, 0, 0, Ms(0)));
        Assert.Empty(pad.Update(PadButton.DPadRight, 0, 0, Ms(300)));                 // inside the first pause
        Assert.Equal(new[] { PadAction.Right }, pad.Update(PadButton.DPadRight, 0, 0, Ms(400)));
        Assert.Empty(pad.Update(PadButton.DPadRight, 0, 0, Ms(450)));
        Assert.Equal(new[] { PadAction.Right }, pad.Update(PadButton.DPadRight, 0, 0, Ms(530)));

        // Long held: the repeat quickens.
        int count = 0;
        for (int t = 1600; t <= 2100; t += 10)
            count += pad.Update(PadButton.DPadRight, 0, 0, Ms(t)).Count;
        Assert.InRange(count, 8, 11); // ~every 55 ms over half a second
    }

    [Fact]
    public void Stick_NeedsToLeanPastTheDeadzone_AndTheStrongerAxisWins()
    {
        var pad = new PadNavigator();
        Assert.Empty(pad.Update(PadButton.None, 12000, 0, Ms(0)));                   // resting drift
        Assert.Equal(new[] { PadAction.Left }, pad.Update(PadButton.None, -30000, 9000, Ms(20)));
        pad.Reset();
        Assert.Equal(new[] { PadAction.Up }, pad.Update(PadButton.None, 5000, 30000, Ms(40)));
        pad.Reset();
        Assert.Equal(new[] { PadAction.Down }, pad.Update(PadButton.None, 0, -30000, Ms(60)));
    }

    [Fact]
    public void ChangingDirection_ActsImmediately()
    {
        var pad = new PadNavigator();
        pad.Update(PadButton.DPadLeft, 0, 0, Ms(0));
        Assert.Equal(new[] { PadAction.Right }, pad.Update(PadButton.DPadRight, 0, 0, Ms(50)));
    }
}

public class BigPictureSortTests
{
    static GameItemViewModel Game(string title, int? minutes = null, DateTime? played = null, bool installed = true) =>
        new(new LibraryItem
        {
            Title = title,
            Entries = new List<GameEntry>
            {
                new()
                {
                    Source = GameSource.Steam, SourceId = title, Title = title, Installed = installed,
                    LaunchUri = "steam://" + title, PlaytimeMinutes = minutes, StoreLastPlayedUtc = played,
                },
            },
        });

    [Fact]
    public void EachOrder()
    {
        var old = Game("Beta", minutes: 600, played: DateTime.UtcNow.AddDays(-30));
        var fresh = Game("Gamma", minutes: 5, played: DateTime.UtcNow.AddHours(-1));
        var never = Game("Alpha");
        var games = new[] { old, fresh, never };

        Assert.Equal(new[] { "Gamma", "Beta", "Alpha" }, BigPictureSort.Recent.Apply(games).Select(g => g.Title));
        Assert.Equal(new[] { "Alpha", "Beta", "Gamma" }, BigPictureSort.Title.Apply(games).Select(g => g.Title));
        Assert.Equal(new[] { "Beta", "Gamma", "Alpha" }, BigPictureSort.MostPlayed.Apply(games).Select(g => g.Title));
    }

    [Fact]
    public void MostPlayed_CountsCogasTiming_Too()
    {
        var store = Game("Store", minutes: 60);
        var timed = Game("Timed");
        timed.Tracked = (120, 3);
        Assert.Equal("Timed", BigPictureSort.MostPlayed.Apply(new[] { store, timed })[0].Title);
    }

    [Fact]
    public void CyclesAndRoundTrips()
    {
        Assert.Equal(BigPictureSort.Title, BigPictureSort.Recent.Next());
        Assert.Equal(BigPictureSort.MostPlayed, BigPictureSort.Title.Next());
        Assert.Equal(BigPictureSort.Recent, BigPictureSort.MostPlayed.Next());
        Assert.Equal(BigPictureSort.MostPlayed, BigPictureSorts.Parse("MostPlayed"));
        Assert.Equal(BigPictureSort.Recent, BigPictureSorts.Parse(null));
        Assert.Equal(BigPictureSort.Recent, BigPictureSorts.Parse("nonsense"));
    }

    [Fact]
    public void RecentlyPlayedTab_StaysRecentFirst_WhateverTheSort()
    {
        var a = Game("Alpha", played: DateTime.UtcNow.AddDays(-5));
        var z = Game("Zulu", played: DateTime.UtcNow.AddHours(-1));
        var n = Game("Never");
        var shelves = BigPictureShelf.Build(new[] { a, z, n }, Array.Empty<(long, string)>(), sort: BigPictureSort.Title);
        Assert.Equal(new[] { "Alpha", "Never", "Zulu" }, shelves[0].Games.Select(g => g.Title));
        var recent = shelves.Single(s => s.Kind == ShelfKind.Recent);
        Assert.Equal(new[] { "Zulu", "Alpha" }, recent.Games.Select(g => g.Title));
    }

    [Fact]
    public void NotInstalled_IsItsOwnTab_AtTheEnd()
    {
        var shelves = BigPictureShelf.Build(
            new[] { Game("Installed") }, Array.Empty<(long, string)>(),
            notInstalled: new[] { Game("Owned B", installed: false), Game("Owned A", installed: false) },
            sort: BigPictureSort.Title);
        var last = shelves[^1];
        Assert.Equal(ShelfKind.NotInstalled, last.Kind);
        Assert.Equal(new[] { "Owned A", "Owned B" }, last.Games.Select(g => g.Title));
        Assert.Single(shelves[0].Games);
    }
}

public class BigPictureSearchTests
{
    static GameItemViewModel Game(string title) =>
        new(new LibraryItem
        {
            Title = title,
            Entries = new List<GameEntry> { new() { Source = GameSource.Steam, SourceId = title, Title = title, Installed = true } },
        });

    static readonly GameItemViewModel[] Library =
    {
        Game("World of Warcraft"),
        Game("Warcraft III"),
        Game("StarCraft II"),
        Game("Far Cry® 4"),
        Game("WATCH_DOGS2"),
    };

    static string[] Find(string q) => BigPictureShelf.Search(Library, q).Select(g => g.Title).ToArray();

    [Fact]
    public void StartsWith_BeforeWordStart_BeforeContains()
    {
        // "Warcraft III" starts with it; "World of Warcraft" has a word that does.
        Assert.Equal(new[] { "Warcraft III", "World of Warcraft" }, Find("war"));
        // Only contained, never at a word's start: the library's order stands.
        Assert.Equal(new[] { "World of Warcraft", "Warcraft III", "StarCraft II" }, Find("craft"));
    }

    [Fact]
    public void CasePunctuationAndSpaces_DoNotMatter()
    {
        Assert.Equal(new[] { "Far Cry® 4" }, Find("farcry"));
        Assert.Equal(new[] { "Far Cry® 4" }, Find("FAR CRY"));
        Assert.Equal(new[] { "WATCH_DOGS2" }, Find("watch dogs"));
    }

    [Fact]
    public void Nothing_ForBlankOrUnknown()
    {
        Assert.Empty(Find("   "));
        Assert.Empty(Find("zelda"));
    }
}
