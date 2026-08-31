namespace Cogas.Models;

public enum LaunchKind
{
    /// <summary>A steam:// or uplay:// style URI handed to the shell.</summary>
    Protocol,

    /// <summary>A packaged app activated through the shell's AppsFolder.</summary>
    ShellApp,

    /// <summary>A real executable on disk, which is the only route that takes arguments freely.</summary>
    Executable,
}

/// <summary>
/// The decision of how to start a game, separated from actually starting one so the
/// rules can be tested. <see cref="Services.Launcher"/> only executes what this returns.
/// </summary>
public sealed record LaunchPlan(LaunchKind Kind, string Target, string? Args, string? WorkingDir)
{
    /// <summary>
    /// Picks the route, in this order:
    ///
    /// 1. an executable the user chose, which wins outright;
    /// 2. the platform's own route when no parameters are set;
    /// 3. the platform's route again when it can carry the parameters itself —
    ///    an executable path takes them as arguments, and Steam takes them through
    ///    the double slash in steam://rungameid/id//args, which keeps the overlay;
    /// 4. otherwise the parameters are dropped, because uplay://, Epic's URI and
    ///    AppsFolder activation have nowhere to put them. Callers check
    ///    <see cref="ArgsNeedExecutable"/> and ask for an executable instead.
    ///
    /// Returns null when the platform offers no route and the user chose no executable.
    /// </summary>
    public static LaunchPlan? Resolve(GameEntry entry, LaunchOptions? options)
    {
        var opts = (options ?? LaunchOptions.None).Trimmed();

        if (opts.ExePath is { } exe)
            return new LaunchPlan(LaunchKind.Executable, exe, opts.Args, ExeWorkingDir(exe, entry));

        if (entry.LaunchUri is not { } uri) return null;

        // The user's parameters replace the platform's; with none set, whatever the
        // platform reported (GOG's registry arguments, a custom game's own) stands.
        var args = opts.Args ?? entry.LaunchArgs;

        if (uri.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
            return new LaunchPlan(LaunchKind.ShellApp, uri, null, null);

        if (uri.Contains("://"))
        {
            var target = entry.Source == GameSource.Steam && args != null
                ? $"{uri}//{args}"
                : uri;
            return new LaunchPlan(LaunchKind.Protocol, target, null, null);
        }

        var dir = entry.InstallDir;
        return new LaunchPlan(LaunchKind.Executable, uri, args,
            !string.IsNullOrEmpty(dir) && Directory.Exists(dir) ? dir : null);
    }

    /// <summary>
    /// True when this platform's launch route cannot carry parameters, so the only way
    /// to pass any is to run the game's executable directly. Drives the Launch Options
    /// dialog, which then insists on an executable rather than saving parameters that
    /// would never arrive.
    /// </summary>
    public static bool ArgsNeedExecutable(GameEntry entry)
    {
        if (entry.LaunchUri is not { } uri) return true;
        if (uri.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return true;
        if (!uri.Contains("://")) return false;              // already an executable
        return entry.Source != GameSource.Steam;             // steam:// has an argument slot
    }

    /// <summary>
    /// A game binary expects the folder it lives in, not the install root: Far Cry 4
    /// runs from bin\, two levels below what Ubisoft calls the install directory.
    /// </summary>
    static string? ExeWorkingDir(string exe, GameEntry entry)
    {
        try
        {
            var dir = Path.GetDirectoryName(exe);
            if (!string.IsNullOrEmpty(dir)) return dir;
        }
        catch { /* fall through to the install directory */ }
        return string.IsNullOrEmpty(entry.InstallDir) ? null : entry.InstallDir;
    }
}
