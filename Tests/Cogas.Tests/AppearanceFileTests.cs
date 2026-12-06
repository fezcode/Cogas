using Cogas.Services;
using Xunit;

namespace Cogas.Tests;

public class AppearanceFileTests
{
    static string TempPath() => Path.Combine(Path.GetTempPath(), "cogas-appearance-" + Guid.NewGuid().ToString("N") + ".json");

    [Fact]
    public void WhatIsWrittenIsReadBack()
    {
        var path = TempPath();
        try
        {
            var settings = new Dictionary<string, string?>
            {
                ["theme"] = "atelier-glass", ["font"] = "mono", ["glass_tint"] = "#6CC3F2",
                ["finder_theme"] = "Light", ["steam_api_key"] = "secret", ["itad_key"] = "secret",
            };

            AppearanceFile.Write(path, k => settings.TryGetValue(k, out var v) ? v : null);
            var read = AppearanceFile.Read(path);

            Assert.NotNull(read);
            Assert.Equal("atelier-glass", read!("theme"));
            Assert.Equal("mono", read("font"));
            Assert.Equal("#6CC3F2", read("glass_tint"));
            Assert.Equal("Light", read("finder_theme"));
            Assert.Null(read("glass_material"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void OnlyAppearanceKeysAreCopiedOut()
    {
        var path = TempPath();
        try
        {
            AppearanceFile.Write(path, k => "value-of-" + k);
            var text = File.ReadAllText(path);

            Assert.DoesNotContain("key", text.Replace("value-of-", ""), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("refresh", text);
            Assert.DoesNotContain("steam", text);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void AMissingFileIsNoAppearance() => Assert.Null(AppearanceFile.Read(TempPath()));

    [Fact]
    public void ABrokenFileIsNoAppearance()
    {
        var path = TempPath();
        try
        {
            File.WriteAllText(path, "{ not json");
            Assert.Null(AppearanceFile.Read(path));
        }
        finally { File.Delete(path); }
    }
}
