using Cogas.Models;
using Cogas.Services;

namespace Cogas.Providers;

/// <summary>Non-store games the user added by hand; stored in the local database.</summary>
public sealed class CustomProvider : IGameProvider
{
    readonly Db _db;

    public CustomProvider(Db db) => _db = db;

    public GameSource Source => GameSource.Custom;

    public Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default) => Task.Run(() =>
        _db.CustomAll().Select(g => new GameEntry
        {
            Source = GameSource.Custom,
            SourceId = g.Id.ToString(),
            Title = g.Title,
            Installed = true,
            InstallDir = SafeDir(g.ExePath),
            LaunchUri = g.ExePath,
            LaunchArgs = g.Args,
            CoverUrl = g.CoverPath,
        }).ToList(), ct);

    static string? SafeDir(string exePath)
    {
        try { return Path.GetDirectoryName(exePath); }
        catch { return null; }
    }
}
