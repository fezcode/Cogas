using System.Diagnostics;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Measures how long a launched game actually ran, by watching for processes whose
/// executables live under the game's install folder.
///
/// Cogas hands every launch to the platform (steam://, an exe, a store URI), so it
/// never owns the game's process. Instead: collect the .exe names under the install
/// directory, wait for one of them to start, then time until none of them are left —
/// which also rides out launcher-then-game handoffs. Matching is by process name, not
/// module path, because reading another process's MainModule needs permissions and
/// matching bitness; a name collision with an unrelated process is the accepted cost.
///
/// Only games with a known install directory can be measured; a session under a
/// minute is noise and is not recorded.
/// </summary>
public sealed class SessionTracker
{
    readonly Db _db;

    // Auxiliary executables that ship beside games and would fake a session.
    static readonly string[] IgnoredNames =
    {
        "unitycrashhandler", "unitycrashhandler64", "crashpad_handler", "crashreportclient",
        "vcredist", "vc_redist", "dxsetup", "dotnetfx", "oalinst", "ueprereqsetup",
        "unins000", "uninstall", "touchup", "activation",
    };

    static readonly TimeSpan WaitForStart = TimeSpan.FromMinutes(4);
    static readonly TimeSpan StartPoll = TimeSpan.FromSeconds(5);
    static readonly TimeSpan RunPoll = TimeSpan.FromSeconds(15);

    public SessionTracker(Db db) => _db = db;

    /// <summary>
    /// The game's process has appeared: title, the store listing launched
    /// (<see cref="GameEntry.Key"/>, when known), and when (UTC). Raised off the UI thread.
    /// </summary>
    public event Action<string, string?, DateTime>? SessionStarted;

    /// <summary>
    /// The watch is over: title, store listing, and minutes played — or -1 when the
    /// game never showed up to be watched. Raised off the UI thread.
    /// </summary>
    public event Action<string, string?, int>? SessionEnded;

    /// <summary>Whether a launch of a game installed here can be timed at all.</summary>
    public static bool CanWatch(string? installDir) =>
        !string.IsNullOrEmpty(installDir) && Directory.Exists(installDir);

    /// <summary>Fire-and-forget: begins watching for the game after a launch.</summary>
    public void Watch(string title, string? installDir, string? entryKey = null)
    {
        if (!CanWatch(installDir)) return;
        _ = Task.Run(() => WatchAsync(title, installDir!, entryKey));
    }

    async Task WatchAsync(string title, string installDir, string? entryKey)
    {
        try
        {
            var names = ExecutableNames(installDir);
            if (names.Count == 0)
            {
                Raise(() => SessionEnded?.Invoke(title, entryKey, -1));
                return;
            }

            // Phase 1: wait for the game (or its launcher chain) to appear.
            var deadline = DateTime.UtcNow + WaitForStart;
            while (!AnyRunning(names))
            {
                if (DateTime.UtcNow > deadline)
                {
                    Raise(() => SessionEnded?.Invoke(title, entryKey, -1));
                    return;
                }
                await Task.Delay(StartPoll).ConfigureAwait(false);
            }

            // Phase 2: the session runs until no matching process is left.
            var startedUtc = DateTime.UtcNow;
            Raise(() => SessionStarted?.Invoke(title, entryKey, startedUtc));
            while (AnyRunning(names))
                await Task.Delay(RunPoll).ConfigureAwait(false);

            var minutes = (int)(DateTime.UtcNow - startedUtc).TotalMinutes;
            if (minutes >= 1)
                _db.SessionAdd(TitleNormalizer.Normalize(title), startedUtc, minutes);
            Raise(() => SessionEnded?.Invoke(title, entryKey, minutes));
        }
        catch
        {
            // Losing one measurement must never surface anywhere.
        }
    }

    /// <summary>A listener that throws must not end the watch, or lose the session.</summary>
    static void Raise(Action a)
    {
        try { a(); }
        catch { }
    }

    static HashSet<string> ExecutableNames(string installDir)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var exe in Directory.EnumerateFiles(installDir, "*.exe", SearchOption.AllDirectories))
            {
                var name = Path.GetFileNameWithoutExtension(exe);
                if (IgnoredNames.Any(bad => name.Contains(bad, StringComparison.OrdinalIgnoreCase)))
                    continue;
                names.Add(name);
                if (names.Count >= 64) break; // a game dir is small; a mislabeled one is not
            }
        }
        catch
        {
            // Unreadable directories just yield fewer candidates.
        }
        return names;
    }

    static bool AnyRunning(HashSet<string> names)
    {
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (names.Contains(p.ProcessName)) return true;
            }
            catch
            {
                // A process can die between enumeration and inspection.
            }
            finally
            {
                p.Dispose();
            }
        }
        return false;
    }
}
