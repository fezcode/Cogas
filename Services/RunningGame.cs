using Cogas.Models;
using Microsoft.Win32;

namespace Cogas.Services;

/// <param name="Title">Known for a game Cogas launched; null when only Steam's app id is known.</param>
/// <param name="EntryKey">The store listing (<see cref="GameEntry.Key"/>), when known.</param>
public sealed record RunningInfo(string? Title, string? EntryKey);

/// <summary>
/// Which game is being played right now, as far as Cogas can tell: a session it is
/// timing itself, or else whatever Steam says it is running. Games started outside
/// Cogas on other stores are not seen.
/// </summary>
public sealed class RunningGame
{
    readonly Func<int> _steamRunningAppId;
    readonly object _lock = new();
    RunningInfo? _session;
    int _steamAppId;

    public RunningGame(SessionTracker? sessions = null, Func<int>? steamRunningAppId = null)
    {
        _steamRunningAppId = steamRunningAppId ?? ReadSteamRunningAppId;
        if (sessions != null)
        {
            sessions.SessionStarted += (title, key, _) => OnSessionStarted(title, key);
            sessions.SessionEnded += (title, _, _) => OnSessionEnded(title);
        }
    }

    /// <summary>Raised when <see cref="Current"/> changes. May come from any thread.</summary>
    public event Action? Changed;

    public RunningInfo? Current
    {
        get
        {
            lock (_lock)
                return _session ?? (_steamAppId > 0 ? new RunningInfo(null, $"{GameSource.Steam}:{_steamAppId}") : null);
        }
    }

    public void OnSessionStarted(string title, string? entryKey) => Update(() => _session = new RunningInfo(title, entryKey));

    public void OnSessionEnded(string title) => Update(() =>
    {
        if (_session != null && string.Equals(_session.Title, title, StringComparison.Ordinal)) _session = null;
    });

    /// <summary>Asks Steam what it is running. Called on a slow timer while the Guides tab is showing.</summary>
    public void Poll()
    {
        int appId;
        try { appId = _steamRunningAppId(); }
        catch { appId = 0; }
        Update(() => _steamAppId = appId);
    }

    void Update(Action change)
    {
        bool changed;
        lock (_lock)
        {
            var before = _session ?? (_steamAppId > 0 ? new RunningInfo(null, $"{GameSource.Steam}:{_steamAppId}") : null);
            change();
            var after = _session ?? (_steamAppId > 0 ? new RunningInfo(null, $"{GameSource.Steam}:{_steamAppId}") : null);
            changed = before != after;
        }
        if (!changed) return;
        try { Changed?.Invoke(); }
        catch { }
    }

    /// <summary>Steam keeps the app id of the running game here; zero when none is.</summary>
    static int ReadSteamRunningAppId()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        return key?.GetValue("RunningAppID") is int id ? id : 0;
    }
}
