using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace Cogas.Services.Guides;

/// <summary>The few file operations the vault needs, each one safe to interrupt.</summary>
public static class GuideFiles
{
    static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>Writes beside the target, then renames over it: a crash leaves the old file whole.</summary>
    public static void WriteAtomic(string path, string text) => WriteAtomic(path, Utf8.GetBytes(text));

    public static void WriteAtomic(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try { File.Delete(temp); } catch { }
            throw;
        }
    }

    public static string ReadText(string path) => File.ReadAllText(path, Utf8);

    /// <summary>Sends a file or folder to the Recycle Bin. Nothing in the vault is deleted outright.</summary>
    public static void Recycle(string path)
    {
        if (Directory.Exists(path))
            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        else if (File.Exists(path))
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
    }

    /// <summary><paramref name="desired"/>, or it with -2, -3… when that name is taken in <paramref name="parent"/>.</summary>
    public static string UniqueChild(string parent, string desired, string extension = "")
    {
        var candidate = Path.Combine(parent, desired + extension);
        for (var n = 2; Directory.Exists(candidate) || File.Exists(candidate); n++)
            candidate = Path.Combine(parent, $"{desired}-{n}{extension}");
        return candidate;
    }

    /// <summary>
    /// A path from a guide file, resolved inside <paramref name="folder"/>; null when it
    /// would leave it. Files come from other people later, so "../" must lead nowhere.
    /// </summary>
    public static string? Inside(string folder, string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) return null;
        try
        {
            var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full : null;
        }
        catch
        {
            return null;
        }
    }
}
