using Cogas.Providers;
using Xunit;

namespace Cogas.Tests;

public class VdfTests
{
    const string LibraryFoldersVdf = """
        "libraryfolders"
        {
        	"0"
        	{
        		"path"		"C:\\Program Files (x86)\\Steam"
        		"label"		""
        		"apps"
        		{
        			"228980"		"455124807"
        		}
        	}
        	"1"
        	{
        		"path"		"D:\\SteamLibrary"
        		"apps"
        		{
        			"620"		"7000000000"
        		}
        	}
        }
        """;

    const string AppManifestAcf = """
        "AppState"
        {
        	"appid"		"620"
        	"universe"		"1"
        	"name"		"Portal 2"
        	"StateFlags"		"4"
        	"installdir"		"Portal 2"
        	"SizeOnDisk"		"12345678901"
        }
        """;

    [Fact]
    public void ParsesLibraryFolders()
    {
        var folders = SteamProvider.ParseLibraryFolders(LibraryFoldersVdf);
        Assert.Equal(2, folders.Count);
        Assert.Contains(@"C:\Program Files (x86)\Steam", folders);
        Assert.Contains(@"D:\SteamLibrary", folders);
    }

    [Fact]
    public void ParsesAppManifest()
    {
        var entry = SteamProvider.ParseAppManifest(AppManifestAcf, @"D:\SteamLibrary\steamapps");
        Assert.NotNull(entry);
        Assert.Equal("620", entry!.SourceId);
        Assert.Equal("Portal 2", entry.Title);
        Assert.True(entry.Installed);
        Assert.Equal(@"D:\SteamLibrary\steamapps\common\Portal 2", entry.InstallDir);
        Assert.Equal(12345678901, entry.SizeBytes);
        Assert.Equal("steam://rungameid/620", entry.LaunchUri);
        Assert.Contains("620", entry.CoverUrl);
    }

    [Fact]
    public void SkipsRedistributables()
    {
        const string acf = """
            "AppState"
            {
            	"appid"		"228980"
            	"name"		"Steamworks Common Redistributables"
            }
            """;
        Assert.Null(SteamProvider.ParseAppManifest(acf, @"C:\x"));
    }

    [Fact]
    public void VdfHandlesCommentsAndEscapes()
    {
        const string vdf = """
            // top comment
            "root"
            {
            	"key"		"va\"lue"
            }
            """;
        var node = Vdf.Parse(vdf).Child("root");
        Assert.NotNull(node);
        Assert.Equal("va\"lue", node!["key"]);
    }
}
