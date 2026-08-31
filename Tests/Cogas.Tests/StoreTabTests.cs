using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public sealed class StoreTabOrderTests : IDisposable
{
    readonly string _root;
    readonly SettingsService _settings;

    public StoreTabOrderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "cogas-tabtests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _settings = new SettingsService(new Db(Path.Combine(_root, "test.db")));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    [Fact]
    public void OrderStartsUnsetSoTheBuiltInOrderStands()
    {
        Assert.Equal("", _settings.StoreTabOrder);
    }

    [Fact]
    public void AReorderSurvivesARestart()
    {
        _settings.StoreTabOrder = "steam,deals";

        var reopened = new SettingsService(new Db(Path.Combine(_root, "test.db")));

        Assert.Equal("steam,deals", reopened.StoreTabOrder);
    }
}
