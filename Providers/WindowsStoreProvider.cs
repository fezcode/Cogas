using System.Text.RegularExpressions;
using System.Xml.Linq;
using Cogas.Models;
using Cogas.Services;

namespace Cogas.Providers;

/// <summary>
/// Installed Microsoft Store and Xbox Game Pass games.
///
/// Two passes. Game Pass installs land in "&lt;drive&gt;:\XboxGames\&lt;Game&gt;\Content" with a
/// MicrosoftGame.config beside the executable, which identifies them outright. Everything
/// else is an MSIX package, and a package manifest carries nothing that separates a game
/// from a calculator — so each candidate is classified against Microsoft's own catalog
/// (see <see cref="MsStoreCatalog"/>) rather than guessed at from its name.
/// </summary>
public sealed class WindowsStoreProvider : IGameProvider
{
    const string PackagesKey =
        @"HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    /// <summary>Folders Game Pass keeps beside its games that are not games.</summary>
    static readonly string[] NonGameXboxFolders =
    {
        "GameSave", "GamingRoot", ".GamingRoot", "DeliveryOptimization", "MSIXVC",
        "Deleted", "Temp", "Cache", "wgs", "pgs",
    };

    /// <summary>
    /// Publishers whose packages are Windows itself. Skipping them up front avoids
    /// hundreds of pointless catalog lookups; it never decides what counts as a game.
    /// </summary>
    static readonly string[] SystemPackagePrefixes =
    {
        "Microsoft.Windows.", "Microsoft.UI.", "Microsoft.VCLibs", "Microsoft.NET.",
        "Microsoft.Services.", "Microsoft.Advertising", "MicrosoftWindows.",
        "Windows.", "c5e2524a-ea46-4f67-841f-6a9465d9d515", "E2A4F912-2574-4A75-9BB0-0D023378592B",
    };

    readonly IRegistryReader _reg;
    readonly MsStoreCatalog _catalog;

    public WindowsStoreProvider(IRegistryReader reg, MsStoreCatalog catalog)
    {
        _reg = reg;
        _catalog = catalog;
    }

    public GameSource Source => GameSource.WindowsStore;

    public async Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default)
    {
        var candidates = await Task.Run(() => CollectPackageCandidates(ct), ct).ConfigureAwait(false);

        // Game Pass games are registered packages too, so their install folder and
        // their package entry describe the same game. Resolving the family name here
        // lets the folder pass claim it first and the package pass skip the duplicate.
        var byIdentity = candidates
            .GroupBy(c => IdentityName(c.Pfn) ?? c.Pfn, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Pfn, StringComparer.OrdinalIgnoreCase);

        var result = await Task.Run(() => ScanXboxFolders(byIdentity, ct), ct).ConfigureAwait(false);

        var seen = result.Select(e => e.SourceId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in await ClassifyPackagesAsync(candidates, ct).ConfigureAwait(false))
            if (seen.Add(entry.SourceId))
                result.Add(entry);

        return result;
    }

    // ---- pass 1: Game Pass install folders ----

    List<GameEntry> ScanXboxFolders(Dictionary<string, string> pfnByIdentity, CancellationToken ct)
    {
        var result = new List<GameEntry>();
        foreach (var drive in SafeDrives())
        {
            var root = Path.Combine(drive, "XboxGames");
            if (!Directory.Exists(root)) continue;

            IEnumerable<string> folders;
            try { folders = Directory.EnumerateDirectories(root); }
            catch { continue; }

            foreach (var folder in folders)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (ReadXboxGameFolder(folder, pfnByIdentity) is { } entry) result.Add(entry);
                }
                catch
                {
                    // one unreadable game folder must not end the scan
                }
            }
        }
        return result;
    }

    static IEnumerable<string> SafeDrives()
    {
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch { yield break; }
        foreach (var d in drives)
        {
            var ready = false;
            try { ready = d.IsReady; } catch { }
            if (ready) yield return d.RootDirectory.FullName;
        }
    }

    public static GameEntry? ReadXboxGameFolder(string folderPath, Dictionary<string, string>? pfnByIdentity = null)
    {
        var folderName = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(folderName)) return null;
        if (NonGameXboxFolders.Contains(folderName, StringComparer.OrdinalIgnoreCase)) return null;

        var content = Path.Combine(folderPath, "Content");
        var dir = Directory.Exists(content) ? content : folderPath;

        var config = Path.Combine(dir, "MicrosoftGame.config");
        var helper = Path.Combine(dir, "gamelaunchhelper.exe");
        // A Game Pass install always has one or the other; without them this is
        // some other folder that happens to live under XboxGames.
        if (!File.Exists(config) && !File.Exists(helper)) return null;

        var title = folderName;
        string? pfn = null;
        string? exe = File.Exists(helper) ? helper : null;

        if (File.Exists(config))
        {
            try
            {
                var doc = XDocument.Load(config);
                var shell = doc.Descendants("ShellVisuals").FirstOrDefault()
                            ?? doc.Descendants("ShellVisualElements").FirstOrDefault();
                var name = shell?.Attribute("DefaultDisplayName")?.Value
                           ?? shell?.Attribute("DisplayName")?.Value;
                if (IsUsableTitle(name)) title = name!;

                // The config states an identity name but not the publisher hash the
                // family name needs, so the registry supplies the matching one.
                var idName = doc.Descendants("Identity").FirstOrDefault()?.Attribute("Name")?.Value;
                if (idName != null && pfnByIdentity != null &&
                    pfnByIdentity.TryGetValue(idName, out var resolved))
                    pfn = resolved;

                var exeName = doc.Descendants("Executable").FirstOrDefault()?.Attribute("Name")?.Value;
                if (!string.IsNullOrWhiteSpace(exeName))
                {
                    var candidate = Path.Combine(dir, exeName);
                    if (File.Exists(candidate)) exe = candidate;
                }
            }
            catch
            {
                // keep the folder-name title
            }
        }

        long? size = null;
        try
        {
            size = new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length);
        }
        catch { }

        return new GameEntry
        {
            Source = GameSource.WindowsStore,
            // Family name where the config gives us one, so the id survives updates.
            SourceId = pfn ?? "xboxgames:" + folderName,
            Title = title,
            Installed = true,
            InstallDir = dir,
            SizeBytes = size is > 0 ? size : null,
            LaunchUri = exe,
        };
    }

    // ---- pass 2: installed MSIX packages, classified against the Store catalog ----

    async Task<List<GameEntry>> ClassifyPackagesAsync(List<PackageCandidate> candidates, CancellationToken ct)
    {
        var lookups = candidates.Select(async c =>
        {
            var info = await _catalog.LookupAsync(c.Pfn, ct).ConfigureAwait(false);
            return (Candidate: c, Info: info);
        });

        var result = new List<GameEntry>();
        foreach (var (candidate, info) in await Task.WhenAll(lookups).ConfigureAwait(false))
        {
            // Unknown to the catalog (offline, or delisted) means we cannot claim it
            // is a game, so it is left out rather than guessed at.
            if (info is not { IsGame: true }) continue;

            result.Add(new GameEntry
            {
                Source = GameSource.WindowsStore,
                SourceId = candidate.Pfn,
                Title = IsUsableTitle(info.Title) ? info.Title! : candidate.FallbackTitle,
                Installed = true,
                InstallDir = candidate.InstallDir,
                LaunchUri = $"shell:AppsFolder\\{candidate.Pfn}!{candidate.AppId}",
                CoverUrl = info.CoverUrl,
            });
        }
        return result;
    }

    sealed record PackageCandidate(string Pfn, string FallbackTitle, string? InstallDir, string AppId);

    List<PackageCandidate> CollectPackageCandidates(CancellationToken ct)
    {
        var byFamily = new Dictionary<string, PackageCandidate>(StringComparer.OrdinalIgnoreCase);

        foreach (var fullName in _reg.SubKeys(PackagesKey))
        {
            ct.ThrowIfCancellationRequested();
            if (SystemPackagePrefixes.Any(p => fullName.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                continue;

            var pfn = ToFamilyName(fullName);
            if (pfn == null || byFamily.ContainsKey(pfn)) continue;

            var key = $@"{PackagesKey}\{fullName}";
            var root = _reg.GetString(key, "PackageRootFolder");
            if (string.IsNullOrWhiteSpace(root)) continue;

            var displayName = _reg.GetString(key, "DisplayName");
            var fallback = IsUsableTitle(displayName) ? displayName! : IdentityName(fullName) ?? fullName;

            byFamily[pfn] = new PackageCandidate(pfn, fallback, root, ReadAppId(root));
        }

        return byFamily.Values.ToList();
    }

    /// <summary>
    /// "Publisher.Name_1.2.3.4_x64__hash" -> "Publisher.Name_hash". Returns null when the
    /// full name is not in that shape.
    /// </summary>
    public static string? ToFamilyName(string packageFullName)
    {
        var m = Regex.Match(packageFullName, @"^(?<name>[^_]+)_[^_]*_[^_]*_[^_]*_(?<hash>[^_]+)$");
        if (m.Success) return $"{m.Groups["name"].Value}_{m.Groups["hash"].Value}";

        // Some names omit the resource-id segment.
        m = Regex.Match(packageFullName, @"^(?<name>[^_]+)_.+__(?<hash>[^_]+)$");
        return m.Success ? $"{m.Groups["name"].Value}_{m.Groups["hash"].Value}" : null;
    }

    static string? IdentityName(string packageFullName)
    {
        var idx = packageFullName.IndexOf('_');
        return idx > 0 ? packageFullName[..idx] : null;
    }

    /// <summary>
    /// The activation id from the package manifest. It is "App" for most packages but
    /// not all, and launching with the wrong one silently does nothing.
    /// </summary>
    public static string ReadAppId(string? packageRoot)
    {
        if (string.IsNullOrWhiteSpace(packageRoot)) return "App";
        try
        {
            var manifest = Path.Combine(packageRoot, "AppxManifest.xml");
            if (!File.Exists(manifest)) return "App";
            return ParseAppId(File.ReadAllText(manifest)) ?? "App";
        }
        catch
        {
            return "App";
        }
    }

    public static string? ParseAppId(string manifestXml)
    {
        var m = Regex.Match(manifestXml, @"<Application\b[^>]*\bId=""(?<id>[^""]+)""");
        return m.Success ? m.Groups["id"].Value : null;
    }

    static bool IsUsableTitle(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        !name.StartsWith("@{", StringComparison.Ordinal) &&
        !name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase);
}
