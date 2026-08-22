using Cogas.Models;

namespace Cogas.Providers;

public sealed class BattleNetProvider : IGameProvider
{
    static readonly string[] UninstallRoots =
    {
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
    };

    // Battle.net launches games by internal product code, not by name; the client
    // exposes no manifest for this, so known titles are mapped by display-name prefix.
    static readonly (string Prefix, string Code)[] Products =
    {
        ("Overwatch", "Pro"),
        ("World of Warcraft", "WoW"),
        ("Diablo IV", "Fen"),
        ("Diablo III", "D3"),
        ("Diablo II: Resurrected", "OSI"),
        ("Hearthstone", "WTCG"),
        ("StarCraft II", "S2"),
        ("StarCraft", "S1"),
        ("Heroes of the Storm", "Hero"),
        ("Warcraft III", "W3"),
    };

    readonly IRegistryReader _reg;

    public BattleNetProvider(IRegistryReader reg) => _reg = reg;

    public GameSource Source => GameSource.BattleNet;

    public static string? ProductCodeFor(string displayName) => Products
        .Where(p => displayName.StartsWith(p.Prefix, StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(p => p.Prefix.Length)
        .Select(p => p.Code)
        .FirstOrDefault();

    public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var result = new List<GameEntry>();
        var bnetExe = FindBattleNetExe();

        foreach (var root in UninstallRoots)
        {
            foreach (var sub in _reg.SubKeys(root))
            {
                var key = $@"{root}\{sub}";
                var publisher = _reg.GetString(key, "Publisher");
                if (publisher == null || !publisher.Contains("Blizzard", StringComparison.OrdinalIgnoreCase)) continue;
                var name = _reg.GetString(key, "DisplayName");
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith("Battle.net", StringComparison.OrdinalIgnoreCase)) continue;

                var code = ProductCodeFor(name);
                string? launch = null, args = null;
                if (bnetExe != null)
                {
                    launch = bnetExe;
                    if (code != null) args = $"--exec=\"launch {code}\"";
                }
                else if (code != null)
                {
                    launch = $"battlenet://{code}";
                }

                result.Add(new GameEntry
                {
                    Source = GameSource.BattleNet,
                    SourceId = name,
                    Title = name,
                    Installed = true,
                    InstallDir = _reg.GetString(key, "InstallLocation"),
                    LaunchUri = launch,
                    LaunchArgs = args,
                });
            }
        }
        return result.DistinctBy(e => e.SourceId).ToList();
    }, ct);

    string? FindBattleNetExe()
    {
        foreach (var root in UninstallRoots)
        {
            var loc = _reg.GetString($@"{root}\Battle.net", "InstallLocation");
            if (!string.IsNullOrWhiteSpace(loc))
            {
                var exe = Path.Combine(loc, "Battle.net.exe");
                if (File.Exists(exe)) return exe;
            }
        }
        var fallback = @"C:\Program Files (x86)\Battle.net\Battle.net.exe";
        return File.Exists(fallback) ? fallback : null;
    }
}
