using Avalonia.Controls;

namespace Cogas.Services;

/// <summary>
/// Tracks what a chrome style writes into the app's resources beyond the theme
/// tokens, so it can all be taken away when another style is worn. Keys that
/// were already there belong to the tokens, which every theme rewrites; only the
/// ones a style added are removed.
/// </summary>
public static class ChromeKeys
{
    static readonly HashSet<string> Added = new(StringComparer.Ordinal);

    public static void Put(IResourceDictionary r, string key, object value)
    {
        if (!r.ContainsKey(key)) Added.Add(key);
        r[key] = value;
    }

    public static void Clear(IResourceDictionary r)
    {
        foreach (var key in Added) r.Remove(key);
        Added.Clear();
    }
}
