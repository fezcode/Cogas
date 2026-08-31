using System.Diagnostics;
using Cogas.Models;

namespace Cogas.Services;

public static class Launcher
{
    public static void Launch(GameEntry entry)
    {
        if (entry.LaunchUri == null)
            throw new InvalidOperationException($"{entry.Source.DisplayName()} offers no launch route for '{entry.Title}'.");

        // Packaged apps are activated through the shell's AppsFolder rather than by
        // path. It has no "://", so it needs its own branch: handing it to
        // ProcessStartInfo directly would treat it as an executable and attach the
        // install directory as a working directory, which activation rejects.
        if (entry.LaunchUri.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", entry.LaunchUri) { UseShellExecute = true });
            return;
        }

        if (entry.LaunchUri.Contains("://"))
        {
            Process.Start(new ProcessStartInfo(entry.LaunchUri) { UseShellExecute = true });
            return;
        }

        var psi = new ProcessStartInfo(entry.LaunchUri) { UseShellExecute = true };
        if (entry.LaunchArgs != null) psi.Arguments = entry.LaunchArgs;
        var dir = entry.InstallDir;
        if (dir != null && Directory.Exists(dir)) psi.WorkingDirectory = dir;
        Process.Start(psi);
    }

    public static void OpenUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    public static void OpenFolder(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var arg = ExplorerArg(path);
        try
        {
            if (File.Exists(arg))
            {
                Process.Start("explorer.exe", $"/select,\"{arg}\"");
            }
            else if (Directory.Exists(arg))
            {
                Process.Start("explorer.exe", $"\"{arg}\"");
            }
        }
        catch
        {
            // fallback: launch path directly
            Process.Start(new ProcessStartInfo(arg) { UseShellExecute = true });
        }
    }

    /// <summary>
    /// Explorer is fussier about paths than .NET is. Ubisoft reports its install
    /// directories as "D:/Apps/.../Far Cry 4/" — forward slashes and a trailing one.
    /// Directory.Exists accepts that happily, which is why the folder looked detected,
    /// but Explorer ignores forward slashes and opens its default folder instead. The
    /// trailing separator is a second trap: inside quotes it escapes the closing quote,
    /// so Explorer is handed 'D:\...\Far Cry 4"'.
    /// </summary>
    public static string ExplorerArg(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            // "D:" on its own means the current directory on D:, which is somewhere else.
            return trimmed.EndsWith(':') ? full : trimmed;
        }
        catch
        {
            // A path GetFullPath refuses is one Explorer will refuse too; let it say so.
            return path;
        }
    }
}
