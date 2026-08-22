using Cogas.Models;

namespace Cogas.Providers;

public sealed class GogProvider : IGameProvider
{
    const string GamesKey = @"HKLM\SOFTWARE\WOW6432Node\GOG.com\Games";

    static readonly string[] GalaxyPaths =
    {
        @"C:\Program Files (x86)\GOG Galaxy\GalaxyClient.exe",
        @"C:\Program Files\GOG Galaxy\GalaxyClient.exe",
    };

    readonly IRegistryReader _reg;

    public GogProvider(IRegistryReader reg) => _reg = reg;

    public GameSource Source => GameSource.Gog;

    public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var result = new List<GameEntry>();
        var galaxy = GalaxyPaths.FirstOrDefault(File.Exists);

        foreach (var id in _reg.SubKeys(GamesKey))
        {
            var key = $@"{GamesKey}\{id}";
            var name = _reg.GetString(key, "gameName");
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!string.IsNullOrEmpty(_reg.GetString(key, "dependsOn"))) continue; // DLC

            var path = _reg.GetString(key, "path");
            var exe = _reg.GetString(key, "exe");
            string? launch = null, args = null;
            if (galaxy != null)
            {
                launch = galaxy;
                args = $"/command=runGame /gameId={id}" + (path != null ? $" /path=\"{path}\"" : "");
            }
            else if (exe != null)
            {
                launch = exe;
            }

            result.Add(new GameEntry
            {
                Source = GameSource.Gog,
                SourceId = id,
                Title = name,
                Installed = true,
                InstallDir = path,
                LaunchUri = launch,
                LaunchArgs = args,
            });
        }
        return result;
    }, ct);
}
