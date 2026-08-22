using Cogas.Models;

namespace Cogas.Providers;

/// <summary>
/// One platform's view of what is installed on this PC. Owned-but-not-installed
/// games come from the platform web APIs (see LibraryService), not from providers.
/// </summary>
public interface IGameProvider
{
    GameSource Source { get; }

    Task<List<GameEntry>> ScanInstalledAsync(CancellationToken ct = default);
}
