using Cogas.Models;
using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class StorageReportTests
{
    [Theory]
    [InlineData(@"D:\Games\Blizzard\Warcraft III", "D:")]
    [InlineData("d:/Games/Ubisoft/WatchDogs2/WATCH_DOGS2/", "D:")]
    [InlineData(@"C:\", "C:")]
    [InlineData(@"\\nas\games\Hades", @"\\nas\games")]
    [InlineData("relative\\folder", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void DriveOf(string? path, string? drive) => Assert.Equal(drive, StorageReport.DriveOf(path));

    static readonly GameFootprint[] Games =
    {
        new("Big", GameSource.Steam, "D:", 100L << 30),
        new("Small", GameSource.Steam, "C:", 10L << 30),
        new("Ubi", GameSource.Ubisoft, "D:", 50L << 30),
        new("Unsized", GameSource.Gog, "E:", 0),
    };

    [Fact]
    public void ByStore_LargestFirst_WithShares()
    {
        var stores = StorageReport.ByStore(Games);
        Assert.Equal(new[] { GameSource.Steam, GameSource.Ubisoft }, stores.Select(s => s.Store));
        Assert.Equal(110L << 30, stores[0].Bytes);
        Assert.Equal(2, stores[0].Count);
        Assert.Equal(110.0 / 160, stores[0].Share, 6);
        Assert.Equal(1.0, stores.Sum(s => s.Share), 6);
    }

    [Fact]
    public void ByDrive_InLetterOrder_SkippingUnsized()
    {
        var drives = StorageReport.ByDrive(Games);
        Assert.Equal(new[] { "C:", "D:" }, drives.Select(d => d.Drive));
        Assert.Equal(150L << 30, drives[1].Bytes);
        Assert.Equal(2, drives[1].Count);
    }

    [Theory]
    [InlineData(0L, "0 MB")]
    [InlineData(512L * 1024, "0.5 MB")]
    [InlineData(850L * 1024 * 1024, "850 MB")]
    [InlineData(35540939571L, "33.1 GB")]          // Warcraft III
    [InlineData(5L << 30, "5 GB")]
    [InlineData(1363167313920L, "1.24 TB")]
    public void Size_ReadsLikeExplorer(long bytes, string text) =>
        Assert.Equal(text, StorageReport.Size(bytes).Replace(',', '.'));
}

public sealed class TempFolder : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "cogas-size-" + Guid.NewGuid().ToString("N"));
    public TempFolder() => Directory.CreateDirectory(Root);

    public void Write(string relative, int bytes)
    {
        var path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch { }
    }
}

public class GameSizeServiceTests
{
    [Fact]
    public void Walk_AddsUpEveryFile_InEverySubfolder()
    {
        using var f = new TempFolder();
        f.Write("game.exe", 1000);
        f.Write(@"data\pak0.bin", 5000);
        f.Write(@"data\maps\a.map", 250);
        Assert.Equal(6250, GameSizeService.Walk(f.Root));
    }

    [Fact]
    public void Walk_MissingFolder_IsZero() =>
        Assert.Equal(0, GameSizeService.Walk(@"C:\nope\not-here"));

    [Fact]
    public async Task Measure_IsCached_AndForwardSlashesFindTheSameEntry()
    {
        using var f = new TempFolder();
        f.Write("game.exe", 4096);
        var dbPath = Path.Combine(f.Root, "..", Path.GetFileName(f.Root) + ".db");
        try
        {
            var service = new GameSizeService(new Db(dbPath));
            Assert.Null(service.Cached(f.Root));
            Assert.Equal(4096, await service.MeasureAsync(f.Root));
            Assert.Equal(4096, service.Cached(f.Root));
            Assert.Equal(4096, service.Cached(f.Root.Replace('\\', '/') + "/"));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { File.Delete(dbPath); } catch { }
        }
    }
}
