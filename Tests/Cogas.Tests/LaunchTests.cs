using Cogas.Models;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class ExplorerArgTests
{
    [Fact]
    public void UbisoftStylePathBecomesSomethingExplorerUnderstands()
    {
        // Ubisoft's registry reports forward slashes and a trailing slash. .NET is
        // happy with both, Explorer is happy with neither, which is why the folder
        // opened as "detected" but never actually appeared.
        Assert.Equal(
            @"D:\Apps\Ubisoft\games\Far Cry 4",
            Launcher.ExplorerArg("D:/Apps/Ubisoft/games/Far Cry 4/"));
    }

    [Fact]
    public void TrailingSeparatorIsTrimmed()
    {
        // A path ending in a backslash escapes the quote that wraps it, so Explorer
        // is handed 'D:\Games\Portal 2"' instead of the folder.
        Assert.Equal(@"D:\Games\Portal 2", Launcher.ExplorerArg(@"D:\Games\Portal 2\"));
    }

    [Fact]
    public void AlreadyCleanPathIsLeftAlone()
    {
        Assert.Equal(@"D:\Games\Portal 2", Launcher.ExplorerArg(@"D:\Games\Portal 2"));
    }

    [Fact]
    public void DriveRootKeepsItsSeparator()
    {
        // "D:" alone means "the current directory on D:", which is a different place.
        Assert.Equal(@"D:\", Launcher.ExplorerArg("D:/"));
    }

    [Fact]
    public void UnusablePathIsPassedThroughUntouched()
    {
        var bad = "D:\\Games\\<bad>|path";
        Assert.Equal(bad, Launcher.ExplorerArg(bad));
    }
}

public class LaunchPlanTests
{
    static GameEntry Ubisoft(string? installDir = @"D:\Games\Far Cry 4") => new()
    {
        Source = GameSource.Ubisoft,
        SourceId = "420",
        Title = "Far Cry 4",
        Installed = true,
        InstallDir = installDir,
        LaunchUri = "uplay://launch/420/0",
    };

    static GameEntry Steam() => new()
    {
        Source = GameSource.Steam,
        SourceId = "620",
        Title = "Portal 2",
        Installed = true,
        InstallDir = @"D:\SteamLibrary\steamapps\common\Portal 2",
        LaunchUri = "steam://rungameid/620",
    };

    static GameEntry Gog() => new()
    {
        Source = GameSource.Gog,
        SourceId = "1207664663",
        Title = "Witcher 3",
        Installed = true,
        InstallDir = @"D:\GOG\Witcher 3",
        LaunchUri = @"D:\GOG\Witcher 3\bin\witcher3.exe",
        LaunchArgs = "--launcher",
    };

    [Fact]
    public void WithoutOptionsThePlatformRouteIsUnchanged()
    {
        var plan = LaunchPlan.Resolve(Ubisoft(), null);

        Assert.NotNull(plan);
        Assert.Equal(LaunchKind.Protocol, plan!.Kind);
        Assert.Equal("uplay://launch/420/0", plan.Target);
        Assert.Null(plan.Args);
    }

    [Fact]
    public void ProtocolOnlyPlatformDropsArgsUntilAnExeIsChosen()
    {
        // uplay:// has no argument slot; pretending otherwise would fail the launch
        // silently. The dialog uses ArgsNeedExecutable to say so up front.
        var plan = LaunchPlan.Resolve(Ubisoft(), new LaunchOptions(null, "-DX11"));

        Assert.Equal(LaunchKind.Protocol, plan!.Kind);
        Assert.Equal("uplay://launch/420/0", plan.Target);
        Assert.Null(plan.Args);
        Assert.True(LaunchPlan.ArgsNeedExecutable(Ubisoft()));
    }

    [Fact]
    public void ExeOverrideBypassesTheLauncherAndCarriesTheArgs()
    {
        var exe = @"D:\Games\Far Cry 4\bin\FarCry4.exe";

        var plan = LaunchPlan.Resolve(Ubisoft(), new LaunchOptions(exe, "-DX11 -windowed"));

        Assert.Equal(LaunchKind.Executable, plan!.Kind);
        Assert.Equal(exe, plan.Target);
        Assert.Equal("-DX11 -windowed", plan.Args);
        // A game binary expects its own folder as the working directory, not the
        // install root two levels up.
        Assert.Equal(@"D:\Games\Far Cry 4\bin", plan.WorkingDir);
    }

    [Fact]
    public void ExeOverrideWorksWithoutAnyArgs()
    {
        var exe = @"D:\Games\Far Cry 4\bin\FarCry4.exe";

        var plan = LaunchPlan.Resolve(Ubisoft(), new LaunchOptions(exe, null));

        Assert.Equal(LaunchKind.Executable, plan!.Kind);
        Assert.Equal(exe, plan.Target);
        Assert.Null(plan.Args);
    }

    [Fact]
    public void SteamTakesArgsThroughItsOwnUriSoTheOverlaySurvives()
    {
        var plan = LaunchPlan.Resolve(Steam(), new LaunchOptions(null, "-novid -high"));

        Assert.Equal(LaunchKind.Protocol, plan!.Kind);
        Assert.Equal("steam://rungameid/620//-novid -high", plan.Target);
        Assert.Null(plan.Args);
        Assert.False(LaunchPlan.ArgsNeedExecutable(Steam()));
    }

    [Fact]
    public void SteamWithoutArgsKeepsThePlainUri()
    {
        var plan = LaunchPlan.Resolve(Steam(), new LaunchOptions(null, "   "));

        Assert.Equal("steam://rungameid/620", plan!.Target);
    }

    [Fact]
    public void ExePathPlatformsTakeArgsDirectly()
    {
        var plan = LaunchPlan.Resolve(Gog(), new LaunchOptions(null, "--skip-intro"));

        Assert.Equal(LaunchKind.Executable, plan!.Kind);
        Assert.Equal(@"D:\GOG\Witcher 3\bin\witcher3.exe", plan.Target);
        Assert.Equal("--skip-intro", plan.Args);
        // Route already accepts arguments, so no exe has to be chosen.
        Assert.False(LaunchPlan.ArgsNeedExecutable(Gog()));
    }

    [Fact]
    public void PlatformArgsSurviveWhenTheUserSetNoneOfTheirOwn()
    {
        // GOG's registry supplies "--launcher"; an empty options row must not eat it.
        var plan = LaunchPlan.Resolve(Gog(), new LaunchOptions(null, null));

        Assert.Equal("--launcher", plan!.Args);
    }

    [Fact]
    public void UserArgsReplaceThePlatformArgs()
    {
        var plan = LaunchPlan.Resolve(Gog(), new LaunchOptions(null, "--skip-intro"));

        Assert.Equal("--skip-intro", plan!.Args);
    }

    [Fact]
    public void PackagedAppsStayOnTheShellRoute()
    {
        var entry = new GameEntry
        {
            Source = GameSource.WindowsStore,
            SourceId = "Pfn!App",
            Title = "Forza",
            Installed = true,
            LaunchUri = @"shell:AppsFolder\Pfn!App",
        };

        var plan = LaunchPlan.Resolve(entry, new LaunchOptions(null, "-windowed"));

        Assert.Equal(LaunchKind.ShellApp, plan!.Kind);
        Assert.Equal(@"shell:AppsFolder\Pfn!App", plan.Target);
        Assert.Null(plan.Args);
        Assert.True(LaunchPlan.ArgsNeedExecutable(entry));
    }

    [Fact]
    public void NoRouteAndNoOverrideMeansNoPlan()
    {
        var entry = new GameEntry
        {
            Source = GameSource.Epic,
            SourceId = "x",
            Title = "Owned but not installed",
        };

        Assert.Null(LaunchPlan.Resolve(entry, null));
    }

    [Fact]
    public void AnOverrideCanGiveARoutelessGameARoute()
    {
        var entry = new GameEntry
        {
            Source = GameSource.Ea,
            SourceId = "x",
            Title = "No uri from the platform",
            Installed = true,
        };

        var plan = LaunchPlan.Resolve(entry, new LaunchOptions(@"D:\Games\X\x.exe", null));

        Assert.Equal(LaunchKind.Executable, plan!.Kind);
        Assert.Equal(@"D:\Games\X\x.exe", plan.Target);
    }
}

public class GameExecutablesTests
{
    static string TempTree(params string[] relativeFiles)
    {
        var root = Path.Combine(Path.GetTempPath(), "cogas-exe-" + Guid.NewGuid().ToString("N"));
        foreach (var rel in relativeFiles)
        {
            var full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            // Size is a tiebreaker, so give each file a length its name encodes.
            File.WriteAllBytes(full, new byte[rel.Length * 16]);
        }
        return root;
    }

    [Fact]
    public void TitleMatchWinsOverEverythingElseInTheFolder()
    {
        var root = TempTree(
            "unins000.exe",
            "UnityCrashHandler64.exe",
            "support/vcredist_x64.exe",
            "bin/FarCry4.exe",
            "bin/FC4Updater.exe");
        try
        {
            var found = GameExecutables.Find(root, "Far Cry 4");

            Assert.Equal("FarCry4.exe", Path.GetFileName(found[0]));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void UninstallersRedistsAndCrashHandlersAreNotOffered()
    {
        var root = TempTree(
            "unins000.exe",
            "UnityCrashHandler64.exe",
            "EasyAntiCheat/EasyAntiCheat_Setup.exe",
            "_CommonRedist/vcredist/2019/vcredist_x64.exe",
            "Game.exe");
        try
        {
            var names = GameExecutables.Find(root, "Game").Select(Path.GetFileName).ToList();

            Assert.Equal(new[] { "Game.exe" }, names);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void WithNoTitleMatchTheLargestBinaryLeads()
    {
        var root = TempTree(
            "a.exe",
            "bin/a-considerably-longer-name.exe");
        try
        {
            var found = GameExecutables.Find(root, "Nothing Alike");

            Assert.Equal("a-considerably-longer-name.exe", Path.GetFileName(found[0]));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void LaunchersAreListedButNeverFirst()
    {
        var root = TempTree("GameLauncher.exe", "Game.exe");
        try
        {
            var names = GameExecutables.Find(root, "Game").Select(Path.GetFileName).ToList();

            Assert.Equal("Game.exe", names[0]);
            Assert.Contains("GameLauncher.exe", names);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"D:\definitely\not\here")]
    public void AMissingFolderYieldsNothingRatherThanThrowing(string? dir)
    {
        Assert.Empty(GameExecutables.Find(dir, "Whatever"));
    }
}

public class LaunchOptionsRoundTripTests : IDisposable
{
    readonly string _root;
    readonly LaunchOptionsService _options;

    static readonly GameEntry Ubisoft = new()
    {
        Source = GameSource.Ubisoft,
        SourceId = "420",
        Title = "Far Cry 4",
        Installed = true,
        LaunchUri = "uplay://launch/420/0",
    };

    public LaunchOptionsRoundTripTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cogas-launchopt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _options = new LaunchOptionsService(new Db(Path.Combine(_root, "test.db")));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void AGameWithNothingSetReportsNone()
    {
        Assert.False(_options.Has(Ubisoft));
        Assert.True(_options.For(Ubisoft).IsEmpty);
    }

    [Fact]
    public void SavedOptionsComeBackAndDriveTheLaunch()
    {
        _options.Set(Ubisoft, new LaunchOptions(@"D:\Games\FC4\bin\FarCry4.exe", "-DX11"));

        var read = _options.For(Ubisoft);
        Assert.Equal(@"D:\Games\FC4\bin\FarCry4.exe", read.ExePath);
        Assert.Equal("-DX11", read.Args);

        var plan = LaunchPlan.Resolve(Ubisoft, read);
        Assert.Equal(LaunchKind.Executable, plan!.Kind);
        Assert.Equal("-DX11", plan.Args);
    }

    [Fact]
    public void ClearingDropsTheRowAndRestoresThePlatformRoute()
    {
        _options.Set(Ubisoft, new LaunchOptions(@"D:\Games\FC4\bin\FarCry4.exe", "-DX11"));
        _options.Set(Ubisoft, LaunchOptions.None);

        Assert.False(_options.Has(Ubisoft));
        Assert.Equal("uplay://launch/420/0", LaunchPlan.Resolve(Ubisoft, _options.For(Ubisoft))!.Target);
    }

    [Fact]
    public void WhitespaceOnlyFieldsCountAsUnset()
    {
        _options.Set(Ubisoft, new LaunchOptions("   ", "  "));

        Assert.False(_options.Has(Ubisoft));
    }

    [Fact]
    public void OptionsAreKeyedPerPlatformNotPerTitle()
    {
        // The same game on two stores launches two different ways; parameters that
        // suit one route must not leak onto the other.
        var steam = new GameEntry
        {
            Source = GameSource.Steam,
            SourceId = "420",
            Title = "Far Cry 4",
            Installed = true,
            LaunchUri = "steam://rungameid/420",
        };

        _options.Set(Ubisoft, new LaunchOptions(null, "-uplay"));

        Assert.True(_options.For(steam).IsEmpty);
    }
}
