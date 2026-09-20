using Cogas.Models;
using Cogas.Providers;

namespace Cogas.Services;

/// <summary>
/// Orchestrates the unified library: runs every provider's installed scan,
/// folds in the owned-games cache, merges duplicates across platforms, and
/// runs the per-platform owned-library syncs.
/// </summary>
public sealed class LibraryService
{
    readonly IReadOnlyList<IGameProvider> _providers;
    readonly Db _db;
    readonly SettingsService _settings;
    readonly SteamWebApi _steam;
    readonly GogApi _gog;
    readonly EpicApi _epic;

    public LibraryService(
        IReadOnlyList<IGameProvider> providers,
        Db db,
        SettingsService settings,
        SteamWebApi steam,
        GogApi gog,
        EpicApi epic)
    {
        _providers = providers;
        _db = db;
        _settings = settings;
        _steam = steam;
        _gog = gog;
        _epic = epic;
    }

    /// <summary>How many platforms a scan will visit, for a determinate progress bar.</summary>
    public int PlatformCount => _providers.Count;

    /// <param name="warn">Receives one message per provider that failed.</param>
    /// <param name="progress">
    /// Called as each platform finishes, with its display name. Providers run
    /// concurrently, so this fires from arbitrary threads and in no fixed order.
    /// </param>
    public async Task<List<LibraryItem>> ScanAsync(
        Action<string>? warn = null, Action<string>? progress = null)
    {
        var all = new List<GameEntry>();
        var scans = _providers.Select(async p =>
        {
            try
            {
                return await p.ScanInstalledAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                warn?.Invoke($"{p.Source.DisplayName()} scan failed: {ex.Message}");
                return new List<GameEntry>();
            }
            finally
            {
                progress?.Invoke(p.Source.DisplayName());
            }
        }).ToList();

        foreach (var list in await Task.WhenAll(scans).ConfigureAwait(false))
            all.AddRange(list);

        // Fold in owned-but-not-installed games. When an owned entry matches an
        // installed one, it only donates its cover art (GOG/Epic installed scans
        // have no cover URLs of their own).
        var owned = _db.OwnedAll();
        var ownedCovers = owned
            .Where(o => o.Cover != null)
            .ToDictionary(o => $"{o.Source}:{o.Id}", o => o.Cover!);
        for (var i = 0; i < all.Count; i++)
        {
            if (all[i].CoverUrl == null && ownedCovers.TryGetValue(all[i].Key, out var cover))
                all[i] = all[i] with { CoverUrl = cover };
        }

        var installedKeys = all.Select(e => e.Key).ToHashSet();
        foreach (var row in owned)
        {
            if (installedKeys.Contains($"{row.Source}:{row.Id}")) continue;
            all.Add(new GameEntry
            {
                Source = row.Source,
                SourceId = row.Id,
                Title = row.Title,
                Installed = false,
                CoverUrl = row.Cover,
                PlaytimeMinutes = row.PlaytimeMinutes,
                Playtime2WeeksMinutes = row.Playtime2WeeksMinutes,
                StoreLastPlayedUtc = row.StoreLastPlayedUtc,
            });
        }

        return Merge(all);
    }

    public static List<LibraryItem> Merge(IEnumerable<GameEntry> entries) => entries
        .GroupBy(e => TitleNormalizer.Normalize(e.Title))
        .Select(g =>
        {
            var list = g
                .GroupBy(e => e.Key)
                .Select(dup => dup.OrderByDescending(e => e.Installed).First())
                .OrderByDescending(e => e.Installed)
                .ToList();
            return new LibraryItem { Title = list[0].Title, Entries = list };
        })
        .OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase)
        .ToList();

    // ---- owned-library sync ----

    public async Task<int> SyncSteamOwnedAsync()
    {
        var key = _settings.SteamApiKey;
        var sid = _settings.SteamId;
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(sid))
            throw new InvalidOperationException("Enter your Steam Web API key and SteamID in Settings first.");
        if (!sid.All(char.IsDigit))
            sid = await _steam.ResolveVanityAsync(key, sid).ConfigureAwait(false)
                  ?? throw new InvalidOperationException($"Could not resolve Steam vanity name '{sid}'.");
        var games = await _steam.GetOwnedGamesAsync(key, sid).ConfigureAwait(false);
        _db.OwnedReplace(GameSource.Steam, games.Select(g => new OwnedRow(
            GameSource.Steam, g.AppId, g.Title, SteamWebApi.CoverFor(g.AppId),
            g.PlaytimeMinutes, g.Playtime2WeeksMinutes, g.LastPlayedUtc)));
        return games.Count;
    }

    public async Task<int> SyncGogOwnedAsync()
    {
        var refresh = _settings.GogRefreshToken
            ?? throw new InvalidOperationException("Connect your GOG account in Settings first.");
        var (access, newRefresh) = await _gog.RefreshAsync(refresh).ConfigureAwait(false);
        _settings.GogRefreshToken = newRefresh;
        var games = await _gog.GetOwnedAsync(access).ConfigureAwait(false);
        _db.OwnedReplace(GameSource.Gog, games);
        return games.Count;
    }

    public async Task<int> SyncEpicOwnedAsync()
    {
        var refresh = _settings.EpicRefreshToken
            ?? throw new InvalidOperationException("Connect your Epic account in Settings first.");
        var (access, newRefresh) = await _epic.RefreshAsync(refresh).ConfigureAwait(false);
        _settings.EpicRefreshToken = newRefresh;

        var items = await _epic.GetLibraryItemsAsync(access).ConfigureAwait(false);
        var owned = new List<(string Id, string Title, string? Cover)>();
        foreach (var nsGroup in items.GroupBy(i => i.Namespace))
        {
            var catalog = await _epic
                .GetCatalogItemsAsync(access, nsGroup.Key, nsGroup.Select(i => i.CatalogItemId).Distinct())
                .ConfigureAwait(false);
            foreach (var it in nsGroup)
            {
                if (catalog.TryGetValue(it.CatalogItemId, out var meta) && meta.IsGame)
                    owned.Add((it.AppName, meta.Title, meta.Cover));
            }
        }
        var dedup = owned.GroupBy(o => o.Id).Select(g => g.First()).ToList();
        _db.OwnedReplace(GameSource.Epic, dedup);
        return dedup.Count;
    }
}
