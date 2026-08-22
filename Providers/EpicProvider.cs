using System.Text.Json;
using Cogas.Models;

namespace Cogas.Providers;

public sealed class EpicProvider : IGameProvider
{
    readonly string _manifestDir;

    public EpicProvider(string? manifestDir = null) => _manifestDir = manifestDir ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Epic", "EpicGamesLauncher", "Data", "Manifests");

    public GameSource Source => GameSource.Epic;

    public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var result = new List<GameEntry>();
        if (!Directory.Exists(_manifestDir)) return result;
        foreach (var file in Directory.EnumerateFiles(_manifestDir, "*.item"))
        {
            try
            {
                var entry = ParseItem(File.ReadAllText(file));
                if (entry != null) result.Add(entry);
            }
            catch
            {
                // one bad manifest must not kill the scan
            }
        }
        return result.DistinctBy(e => e.SourceId).ToList();
    }, ct);

    public static GameEntry? ParseItem(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        string? S(string name) =>
            r.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

        var app = S("AppName");
        var title = S("DisplayName");
        if (app == null || string.IsNullOrWhiteSpace(title)) return null;

        if (r.TryGetProperty("bIsIncompleteInstall", out var inc) && inc.ValueKind == JsonValueKind.True) return null;

        // DLC points at its parent game via MainGameAppName.
        var mainApp = S("MainGameAppName");
        if (!string.IsNullOrEmpty(mainApp) && !string.Equals(mainApp, app, StringComparison.OrdinalIgnoreCase)) return null;

        if (r.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array)
        {
            var list = cats.EnumerateArray()
                .Where(c => c.ValueKind == JsonValueKind.String)
                .Select(c => c.GetString())
                .ToList();
            if (list.Count > 0 && !list.Contains("games")) return null;
        }

        var ns = S("CatalogNamespace");
        var itemId = S("CatalogItemId");
        long? size = null;
        if (r.TryGetProperty("InstallSize", out var sz) && sz.ValueKind == JsonValueKind.Number && sz.TryGetInt64(out var bytes) && bytes > 0)
            size = bytes;

        return new GameEntry
        {
            Source = GameSource.Epic,
            SourceId = app,
            Title = title,
            Installed = true,
            InstallDir = S("InstallLocation"),
            SizeBytes = size,
            LaunchUri = $"com.epicgames.launcher://apps/{ns}%3A{itemId}%3A{app}?action=launch&silent=true",
        };
    }
}
