using Microsoft.Win32;

namespace Cogas.Providers;

/// <summary>Thin read-only registry seam so providers are testable without real machine state.</summary>
public interface IRegistryReader
{
    /// <param name="path">Hive-prefixed path, e.g. <c>HKLM\SOFTWARE\WOW6432Node\GOG.com\Games</c>.</param>
    string[] SubKeys(string path);

    string? GetString(string path, string name);
}

public sealed class WindowsRegistryReader : IRegistryReader
{
    public string[] SubKeys(string path)
    {
        try
        {
            using var key = Open(path);
            return key?.GetSubKeyNames() ?? Array.Empty<string>();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public string? GetString(string path, string name)
    {
        try
        {
            using var key = Open(path);
            return key?.GetValue(name)?.ToString();
        }
        catch
        {
            return null;
        }
    }

    static RegistryKey? Open(string path)
    {
        var idx = path.IndexOf('\\');
        if (idx < 0) return null;
        var hive = path[..idx] switch
        {
            "HKLM" => Registry.LocalMachine,
            "HKCU" => Registry.CurrentUser,
            _ => null,
        };
        return hive?.OpenSubKey(path[(idx + 1)..]);
    }
}

/// <summary>In-memory registry for tests. Keys map full paths to value dictionaries.</summary>
public sealed class FakeRegistry : IRegistryReader
{
    public Dictionary<string, Dictionary<string, string>> Keys { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string[] SubKeys(string path) => Keys.Keys
        .Where(k => k.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase))
        .Select(k => k[(path.Length + 1)..].Split('\\')[0])
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    public string? GetString(string path, string name) =>
        Keys.TryGetValue(path, out var vals) && vals.TryGetValue(name, out var v) ? v : null;
}
