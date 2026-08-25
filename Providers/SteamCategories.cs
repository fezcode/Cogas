using Cogas.Models;

namespace Cogas.Providers;

/// <summary>
/// Steam's own per-game categories, read from the local client.
///
/// Steam has kept these in <c>userdata/&lt;account&gt;/7/remote/sharedconfig.vdf</c> as
/// per-app "tags" for years, and that file is plain KeyValues, which
/// <see cref="Vdf"/> already parses.
///
/// Read-only, deliberately. The modern library's Collections live in a cloud-synced
/// Chromium LevelDB, and anything written there is overwritten on the next sync, so
/// Cogas imports categories and never writes them back.
/// </summary>
public static class SteamCategories
{
    /// <summary>Category name to the Steam appids filed under it.</summary>
    public static Dictionary<string, List<string>> ParseSharedConfig(string vdfText)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        // The root key is UserRoamingConfigStore or UserLocalConfigStore depending on
        // where Steam wrote it, so walk whatever single root is there rather than
        // naming it. Vdf's dictionaries are already case-insensitive.
        var root = Vdf.Parse(vdfText);
        foreach (var store in root.Children.Values)
        {
            var apps = store.Child("Software")?.Child("Valve")?.Child("Steam")?.Child("Apps");
            if (apps == null) continue;

            foreach (var (appId, app) in apps.Children)
            {
                var tags = app.Child("tags");
                if (tags == null) continue;

                // tags is an index-keyed list: "0" "Backlog", "1" "Favorites".
                foreach (var name in tags.Values.Values)
                {
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    if (!result.TryGetValue(name, out var list))
                        result[name] = list = new List<string>();
                    if (!list.Contains(appId, StringComparer.Ordinal)) list.Add(appId);
                }
            }
        }
        return result;
    }

    /// <summary>
    /// Every <c>sharedconfig.vdf</c> under a Steam install — one per signed-in account.
    /// </summary>
    public static List<string> SharedConfigPaths(string steamRoot)
    {
        var result = new List<string>();
        var userdata = Path.Combine(steamRoot, "userdata");
        if (!Directory.Exists(userdata)) return result;

        foreach (var account in Directory.EnumerateDirectories(userdata))
        {
            var path = Path.Combine(account, "7", "remote", "sharedconfig.vdf");
            if (File.Exists(path)) result.Add(path);
        }
        return result;
    }
}
