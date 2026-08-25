using System.Text.Json;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Achievement standing for Steam games, fetched when a game is actually looked at.
///
/// Never in bulk. GetPlayerAchievements is one keyed request per game, so a sweep of a
/// large library would burn through the key's daily budget for data almost none of
/// which would be read. Opening a game's details costs two requests, one of which
/// (rarity) needs no key, and the result is cached for a day.
///
/// Needs the profile's game details to be public. When they are not, Steam answers
/// with success:false and the panel simply shows nothing.
/// </summary>
public sealed class AchievementService
{
    readonly Db _db;
    readonly SettingsService _settings;
    readonly SteamWebApi _steam;

    // Two at a time: the same courtesy the review lookup shows the store endpoints.
    readonly SemaphoreSlim _gate = new(2);

    static readonly TimeSpan CacheFor = TimeSpan.FromDays(1);

    public AchievementService(Db db, SettingsService settings, SteamWebApi steam)
    {
        _db = db;
        _settings = settings;
        _steam = steam;
    }

    /// <summary>Configured well enough to ask at all.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_settings.SteamApiKey) && !string.IsNullOrWhiteSpace(_settings.SteamId);

    /// <summary>
    /// Achievements for a library item, or null when it is not a Steam game, the key is
    /// missing, or Steam declined. Cached results are returned without a request.
    /// </summary>
    public async Task<AchievementSummary?> GetAsync(LibraryItem item, CancellationToken ct = default)
    {
        var appId = item.Entries.FirstOrDefault(e =>
            e.Source == GameSource.Steam && e.SourceId.All(char.IsAsciiDigit) && e.SourceId.Length > 0)?.SourceId;
        if (appId == null || !IsConfigured) return null;

        if (ReadCache(appId) is { } cached) return cached;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (ReadCache(appId) is { } afterWait) return afterWait;

            var steamId = _settings.SteamId!;
            if (!steamId.All(char.IsDigit))
            {
                steamId = await _steam.ResolveVanityAsync(_settings.SteamApiKey!, steamId).ConfigureAwait(false)
                          ?? "";
                if (steamId.Length == 0) return null;
            }

            var summary = await _steam
                .GetAchievementsAsync(_settings.SteamApiKey!, steamId, appId, ct)
                .ConfigureAwait(false);

            // A game with no achievements at all is still worth caching, so the same
            // empty answer is not re-fetched every time its details are opened.
            _db.AchievementsSet(appId, summary.Unlocked, summary.Total, Serialize(summary));
            return summary;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch
        {
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    AchievementSummary? ReadCache(string appId)
    {
        var row = _db.AchievementsGet(appId);
        if (row == null) return null;
        if (row.Value.UpdatedUtc is not { } stamped || DateTime.UtcNow - stamped > CacheFor) return null;

        var items = Deserialize(row.Value.Payload);
        return new AchievementSummary(row.Value.Unlocked, row.Value.Total, items);
    }

    // The payload is a display cache, not a schema. Kept as plain JSON so a shape
    // change just misses the cache rather than throwing.
    static string? Serialize(AchievementSummary s) =>
        s.Total == 0 ? null : JsonSerializer.Serialize(s.Achievements);

    static IReadOnlyList<SteamAchievement> Deserialize(string? payload)
    {
        if (string.IsNullOrEmpty(payload)) return Array.Empty<SteamAchievement>();
        try
        {
            return JsonSerializer.Deserialize<List<SteamAchievement>>(payload)
                   ?? (IReadOnlyList<SteamAchievement>)Array.Empty<SteamAchievement>();
        }
        catch
        {
            return Array.Empty<SteamAchievement>();
        }
    }
}
