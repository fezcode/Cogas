using System.Text.Json;

namespace Cogas.Services;

/// <summary>
/// A copy of the appearance settings in a small file beside the database, so the
/// window can be dressed before it is first shown. Settings live in SQLite, which
/// the app deliberately does not open until the window is up; without this a
/// glass or acrylic theme would flash the built-in look first. The database stays
/// the truth: the file is rewritten from it, and a missing or broken file only
/// means the app starts in the built-in look and corrects itself after boot.
/// </summary>
public static class AppearanceFile
{
    public const string FileName = "appearance.json";

    /// <summary>The settings that decide how the window looks; nothing else is copied out.</summary>
    static readonly string[] Keys =
    {
        "theme", "font",
        "glass_material", "glass_tint", "glass_glassiness", "glass_transparency", "glass_color_level",
        "finder_theme", "finder_accent", "finder_window_transparency", "finder_sidebar_transparency",
        "finder_reduce_transparency", "finder_window_buttons",
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "fezcode", "cogas", FileName);

    /// <summary>A lookup over the file's values, or null when there is no usable file.</summary>
    public static Func<string, string?>? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var values = JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(path));
            if (values == null) return null;
            return key => values.TryGetValue(key, out var v) ? v : null;
        }
        catch
        {
            return null;
        }
    }

    public static void Write(string path, Func<string, string?> get)
    {
        try
        {
            var values = new Dictionary<string, string?>();
            foreach (var key in Keys)
                if (get(key) is { } value) values[key] = value;
            File.WriteAllText(path, JsonSerializer.Serialize(values));
        }
        catch
        {
            // Only the first frame depends on this file; failing to write it is not worth an error.
        }
    }
}
