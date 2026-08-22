using System.Text.RegularExpressions;
using Cogas.Models;

namespace Cogas.Providers;

public sealed class EaProvider : IGameProvider
{
    static readonly string[] UninstallRoots =
    {
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
    };

    static readonly string[] SkipNames = { "EA app", "EA Desktop", "Origin" };

    readonly IRegistryReader _reg;

    public EaProvider(IRegistryReader reg) => _reg = reg;

    public GameSource Source => GameSource.Ea;

    public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var result = new List<GameEntry>();
        foreach (var root in UninstallRoots)
        {
            foreach (var sub in _reg.SubKeys(root))
            {
                var key = $@"{root}\{sub}";
                var publisher = _reg.GetString(key, "Publisher");
                if (publisher == null || !publisher.Contains("Electronic Arts", StringComparison.OrdinalIgnoreCase)) continue;
                var name = _reg.GetString(key, "DisplayName");
                if (string.IsNullOrWhiteSpace(name)) continue;
                if (SkipNames.Any(s => name.Equals(s, StringComparison.OrdinalIgnoreCase))) continue;
                if (name.Contains("anticheat", StringComparison.OrdinalIgnoreCase)) continue;

                var installDir = _reg.GetString(key, "InstallLocation");
                var contentId = TryReadContentId(installDir);

                result.Add(new GameEntry
                {
                    Source = GameSource.Ea,
                    SourceId = name,
                    Title = name,
                    Installed = true,
                    InstallDir = installDir,
                    // Without a content id EA offers no reliable launch route; the UI
                    // shows the game but disables Launch.
                    LaunchUri = contentId != null ? $"origin2://game/launch?offerIds={contentId}" : null,
                });
            }
        }
        return result.DistinctBy(e => e.SourceId).ToList();
    }, ct);

    static string? TryReadContentId(string? installDir)
    {
        if (string.IsNullOrWhiteSpace(installDir)) return null;
        try
        {
            var xmlPath = Path.Combine(installDir, "__Installer", "installerdata.xml");
            return File.Exists(xmlPath) ? ParseContentId(File.ReadAllText(xmlPath)) : null;
        }
        catch
        {
            return null;
        }
    }

    public static string? ParseContentId(string xml)
    {
        var m = Regex.Match(xml, @"<contentID>\s*([^<\s][^<]*?)\s*</contentID>", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }
}
