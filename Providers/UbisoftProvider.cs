using Cogas.Models;

namespace Cogas.Providers;

public sealed class UbisoftProvider : IGameProvider
{
    const string InstallsKey = @"HKLM\SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs";

    static readonly string[] UninstallRoots =
    {
        @"HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
    };

    readonly IRegistryReader _reg;

    public UbisoftProvider(IRegistryReader reg) => _reg = reg;

    public GameSource Source => GameSource.Ubisoft;

    public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) => Task.Run(() =>
    {
        var result = new List<GameEntry>();
        foreach (var id in _reg.SubKeys(InstallsKey))
        {
            var installDir = _reg.GetString($@"{InstallsKey}\{id}", "InstallDir");
            var name = UninstallRoots
                           .Select(root => _reg.GetString($@"{root}\Uplay Install {id}", "DisplayName"))
                           .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                       ?? LeafDirName(installDir);
            if (string.IsNullOrWhiteSpace(name)) continue;

            result.Add(new GameEntry
            {
                Source = GameSource.Ubisoft,
                SourceId = id,
                Title = name,
                Installed = true,
                InstallDir = installDir,
                LaunchUri = $"uplay://launch/{id}/0",
            });
        }
        return result;
    }, ct);

    static string? LeafDirName(string? dir) =>
        string.IsNullOrWhiteSpace(dir) ? null : new DirectoryInfo(dir.TrimEnd('/', '\\')).Name;
}
