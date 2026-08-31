using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Finds the binary a game actually runs from, for the platforms whose launch route
/// cannot carry parameters. An install folder holds a dozen executables and only one
/// of them is the game, so the candidates are ranked rather than guessed at: the
/// dialog offers the whole list and preselects the best.
/// </summary>
public static class GameExecutables
{
    /// <summary>Not the game, on any platform, ever. Dropped from the list entirely.</summary>
    static readonly string[] NeverTheGame =
    {
        "unins", "uninstall", "setup", "install", "redist", "dxsetup", "dxwebsetup",
        "directx", "dotnetfx", "oalinst", "prereq", "crashhandler", "crashreport",
        "crashpad", "anticheat", "battleye", "beservice", "dumpreport", "sendreport",
        "activation", "vcredist", "vc_redist",
    };

    /// <summary>Folders that only ever hold other people's installers.</summary>
    static readonly string[] SkipFolders =
    {
        "_commonredist", "commonredist", "redist", "_redist", "redistributables",
        "directx", "vcredist", "dotnet", "dotnetfx", "easyanticheat", "battleye",
        "prerequisites", "__installer",
    };

    /// <summary>Plausibly the game, but usually the thing next to it.</summary>
    static readonly string[] Sidecars =
    {
        "launcher", "updater", "update", "config", "settings", "editor", "server",
        "dedicated", "benchmark", "helper", "service", "report", "console", "tool",
    };

    /// <summary>Where game binaries actually live when they are not in the root.</summary>
    static readonly string[] BinFolders = { "bin", "binaries", "win64", "win32", "x64", "game" };

    const int MaxDepth = 5;
    const int MaxFiles = 4000;

    /// <summary>Best candidate first; empty when the folder is missing or holds nothing usable.</summary>
    public static List<string> Find(string? installDir, string title, int limit = 30)
    {
        if (string.IsNullOrWhiteSpace(installDir)) return new List<string>();

        var root = installDir.Trim();
        if (!Directory.Exists(root)) return new List<string>();

        var found = new List<string>();
        Walk(root, 0, found);

        var wanted = Squash(title);
        return found
            .Select(path => (Path: path, Score: Score(path, root, wanted)))
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .Take(limit)
            .Select(c => c.Path)
            .ToList();
    }

    static void Walk(string dir, int depth, List<string> into)
    {
        if (depth > MaxDepth || into.Count >= MaxFiles) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.exe"))
            {
                if (into.Count >= MaxFiles) return;
                var name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                if (NeverTheGame.Any(n => name.Contains(n, StringComparison.Ordinal))) continue;
                into.Add(file);
            }

            foreach (var sub in Directory.EnumerateDirectories(dir))
            {
                var leaf = Path.GetFileName(sub).ToLowerInvariant();
                if (SkipFolders.Contains(leaf)) continue;
                Walk(sub, depth + 1, into);
            }
        }
        catch
        {
            // An unreadable folder is one fewer candidate, not a failed search.
        }
    }

    static double Score(string path, string root, string wanted)
    {
        var name = Squash(Path.GetFileNameWithoutExtension(path));
        double score = 0;

        if (name.Length > 0 && wanted.Length > 0)
        {
            if (name == wanted) score += 100;
            else if (name.Length >= 4 && (wanted.Contains(name, StringComparison.Ordinal) ||
                                          name.Contains(wanted, StringComparison.Ordinal)))
                score += 55;
        }

        var lower = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        if (Sidecars.Any(s => lower.Contains(s, StringComparison.Ordinal))) score -= 40;

        var relative = Path.GetRelativePath(root, path);
        var segments = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (segments.Take(segments.Length - 1).Any(s => BinFolders.Contains(s.ToLowerInvariant())))
            score += 15;
        score -= (segments.Length - 1) * 3;

        // The game is nearly always the biggest binary in the folder, but only as a
        // tiebreaker: a well-named small launcher must not outrank a matching exe.
        try { score += Math.Min(20, Math.Log2(new FileInfo(path).Length + 1)); }
        catch { /* size is a nicety, not a requirement */ }

        return score;
    }

    /// <summary>"Far Cry 4" and "FarCry4" have to compare equal, so spaces go too.</summary>
    static string Squash(string s) => TitleNormalizer.Normalize(s).Replace(" ", "");
}
