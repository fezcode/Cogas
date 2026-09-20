using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public sealed class SettingsCacheTests : IDisposable
{
    readonly string _root;
    readonly string _dbPath;
    readonly Db _db;

    public SettingsCacheTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cogas-settingscache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _dbPath = Path.Combine(_root, "test.db");
        _db = new Db(_dbPath);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void SettingsAllReturnsEverythingInOneRead()
    {
        _db.SettingSet("theme", "midnight");
        _db.SettingSet("font", "mono");
        _db.SettingSet("country", "TR");

        var all = _db.SettingsAll();

        Assert.Equal(3, all.Count);
        Assert.Equal("midnight", all["theme"]);
        Assert.Equal("mono", all["font"]);
        Assert.Equal("TR", all["country"]);
    }

    [Fact]
    public void ReadsComeBackFromTheCache()
    {
        _db.SettingSet("theme", "midnight");

        var settings = new SettingsService(_db);

        Assert.Equal("midnight", settings.Get("theme"));
    }

    [Fact]
    public void AMissingKeyIsNull()
    {
        var settings = new SettingsService(_db);

        Assert.Null(settings.Get("never-set"));
    }

    [Fact]
    public void AWriteUpdatesBothTheCacheAndTheDatabase()
    {
        var settings = new SettingsService(_db);

        settings.Set("theme", "forest");

        Assert.Equal("forest", settings.Get("theme"));
        // A second service reads the table fresh, so this proves the write landed.
        Assert.Equal("forest", new SettingsService(_db).Get("theme"));
    }

    [Fact]
    public void ClearingAKeyIsRememberedAsNull()
    {
        var settings = new SettingsService(_db);
        settings.Set("itad_key", "abc");

        settings.Set("itad_key", null);

        Assert.Null(settings.Get("itad_key"));
        Assert.Null(new SettingsService(_db).Get("itad_key"));
    }

    [Fact]
    public void TypedPropertiesRoundTripThroughTheCache()
    {
        var settings = new SettingsService(_db);
        var when = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);

        settings.LastLibraryScanUtc = when;

        Assert.Equal(when, settings.LastLibraryScanUtc);
        Assert.Equal(when, new SettingsService(_db).LastLibraryScanUtc);
    }
}
