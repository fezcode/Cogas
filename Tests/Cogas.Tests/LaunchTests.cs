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
