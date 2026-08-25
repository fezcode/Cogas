using Cogas.Models;

namespace Cogas.Providers;

public sealed class SteamProvider : IGameProvider
{
    static readonly HashSet<string> ExcludedAppIds = new() { "228980" }; // Steamworks Common Redistributables
    static readonly string[] ExcludedNameFragments = { "Steamworks Common", "Proton ", "Steam Linux Runtime" };

    readonly IRegistryReader _reg;

    public SteamProvider(IRegistryReader reg) => _reg = reg;

    public GameSource Source => GameSource.Steam;

    public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var result = new List<GameEntry>();
        var root = InstallRoot();
        if (root == null) return result;

        foreach (var lib in GetLibraryFolders(root))
        {
            var steamapps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(steamapps)) continue;
            foreach (var acf in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
            {
                try
                {
                    var entry = ParseAppManifest(File.ReadAllText(acf), steamapps);
                    if (entry != null) result.Add(entry);
                }
                catch
                {
                    // one corrupt manifest must not kill the scan
                }
            }
        }
        return result.DistinctBy(e => e.SourceId).ToList();
    }, ct);

    /// <summary>Where Steam is installed, or null when it is not on this machine.</summary>
    public string? InstallRoot()
    {
        var root = _reg.GetString(@"HKLM\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
                   ?? _reg.GetString(@"HKCU\SOFTWARE\Valve\Steam", "SteamPath");
        return root != null && Directory.Exists(root) ? root : null;
    }

    public static List<string> GetLibraryFolders(string steamRoot)
    {
        var list = new List<string> { steamRoot };
        var vdfPath = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(vdfPath)) list.AddRange(ParseLibraryFolders(File.ReadAllText(vdfPath)));
        }
        catch
        {
            // fall back to the root library alone
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static List<string> ParseLibraryFolders(string vdfText)
    {
        var result = new List<string>();
        var root = Vdf.Parse(vdfText).Child("libraryfolders");
        if (root == null) return result;
        foreach (var folder in root.Children.Values)
        {
            var path = folder["path"];
            if (!string.IsNullOrWhiteSpace(path)) result.Add(path);
        }
        return result;
    }

    public static GameEntry? ParseAppManifest(string acfText, string steamappsDir)
    {
        var app = Vdf.Parse(acfText).Child("AppState");
        var appId = app?["appid"];
        var name = app?["name"];
        if (app == null || string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name)) return null;
        if (ExcludedAppIds.Contains(appId)) return null;
        if (ExcludedNameFragments.Any(f => name.Contains(f, StringComparison.OrdinalIgnoreCase))) return null;

        var installDirName = app["installdir"];
        long? size = long.TryParse(app["SizeOnDisk"], out var s) && s > 0 ? s : null;

        return new GameEntry
        {
            Source = GameSource.Steam,
            SourceId = appId,
            Title = name,
            Installed = true,
            InstallDir = installDirName != null ? Path.Combine(steamappsDir, "common", installDirName) : null,
            SizeBytes = size,
            LaunchUri = $"steam://rungameid/{appId}",
            CoverUrl = CoverFor(appId),
        };
    }

    public static string CoverFor(string appId) =>
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg";
}
