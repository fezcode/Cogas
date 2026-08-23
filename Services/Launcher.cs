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
        try
        {
            if (File.Exists(path))
            {
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            }
            else if (Directory.Exists(path))
            {
                Process.Start("explorer.exe", $"\"{path}\"");
            }
        }
        catch
        {
            // fallback: launch path directly
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
    }
}
