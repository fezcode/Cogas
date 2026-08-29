using System.Text.Json;
using Cogas.Models;

namespace Cogas.Providers;

/// <summary>
/// Steam's own per-game categories, read from the local client.
///
/// Two generations of file. The classic library kept categories as per-app "tags"
/// in <c>userdata/&lt;account&gt;/7/remote/sharedconfig.vdf</c> — plain KeyValues,
/// which <see cref="Vdf"/> parses. The library Steam shipped in 2019 replaced them
/// with Collections, synced through the client's cloud storage and mirrored to
/// <c>userdata/&lt;account&gt;/config/cloudstorage/cloud-storage-namespace-*.json</c>:
/// a JSON array of <c>[key, record]</c> pairs whose <c>user-collections.*</c> records
/// each carry one collection as a JSON string. A current install has the old file
/// too, but with no tags in it, so both are read and merged.
///
/// Read-only, deliberately. The cloud file is overwritten from Steam's servers on
/// the next sync, so anything written there is lost; Cogas imports and never writes
/// back.
/// </summary>
public static class SteamCategories
{
    /// <summary>
    /// Category name to the Steam appids filed under it, from either file format —
    /// picked by extension, since the two share nothing but their purpose.
    /// </summary>
    public static Dictionary<string, List<string>> Parse(string path, string text) =>
        path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? ParseCloudCollections(text)
            : ParseSharedConfig(text);

    /// <summary>Category name to the Steam appids filed under it (classic tags).</summary>
    public static Dictionary<string, List<string>> ParseSharedConfig(string vdfText)
    {
        var result = NewMap();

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
                    Put(result, name, appId);
            }
        }
        return result;
    }

    /// <summary>
    /// Collection name to the Steam appids in it, from a cloud-storage namespace file.
    /// Steam's built-in "hidden" collection is skipped — hiding is a library setting,
    /// not a shelf — and so are deleted records and dynamic collections with nothing
    /// pinned, which hold a filter rather than games.
    /// </summary>
    public static Dictionary<string, List<string>> ParseCloudCollections(string json)
    {
        var result = NewMap();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;

        foreach (var pair in doc.RootElement.EnumerateArray())
        {
            // Each entry is [key, record]; the key is repeated inside the record, but
            // the outer one is the one always present.
            if (pair.ValueKind != JsonValueKind.Array || pair.GetArrayLength() < 2) continue;
            var key = pair[0];
            var record = pair[1];
            if (key.ValueKind != JsonValueKind.String ||
                !key.GetString()!.StartsWith("user-collections.", StringComparison.Ordinal) ||
                record.ValueKind != JsonValueKind.Object)
                continue;
            if (record.TryGetProperty("is_deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True)
                continue;
            if (!record.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String)
                continue;

            ReadCollection(value.GetString()!, result);
        }
        return result;
    }

    static void ReadCollection(string json, Dictionary<string, List<string>> into)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException) { return; } // one bad record should not sink the rest

        using (doc)
        {
            var c = doc.RootElement;
            if (c.ValueKind != JsonValueKind.Object) return;
            if (c.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String &&
                string.Equals(id.GetString(), "hidden", StringComparison.Ordinal))
                return;
            if (!c.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String) return;
            var name = n.GetString()!;

            // "removed" is the sync delta the client has yet to reconcile; honour it so
            // a game taken out on another machine does not come back here.
            var removed = AppIds(c, "removed").ToHashSet(StringComparer.Ordinal);
            foreach (var appId in AppIds(c, "added"))
                if (!removed.Contains(appId))
                    Put(into, name, appId);
        }
    }

    static IEnumerable<string> AppIds(JsonElement collection, string property)
    {
        if (!collection.TryGetProperty(property, out var list) || list.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var id in list.EnumerateArray())
        {
            if (id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var n) && n > 0)
                yield return n.ToString();
            else if (id.ValueKind == JsonValueKind.String && id.GetString() is { Length: > 0 } s && s.All(char.IsDigit))
                yield return s;
        }
    }

    static void Put(Dictionary<string, List<string>> map, string? name, string appId)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!map.TryGetValue(name, out var list)) map[name] = list = new List<string>();
        if (!list.Contains(appId, StringComparer.Ordinal)) list.Add(appId);
    }

    static Dictionary<string, List<string>> NewMap() => new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Every file under a Steam install that may hold categories — the classic
    /// sharedconfig.vdf and the cloud-storage namespace files, per signed-in account.
    /// </summary>
    public static List<string> CollectionFiles(string steamRoot)
    {
        var result = new List<string>();
        var userdata = Path.Combine(steamRoot, "userdata");
        if (!Directory.Exists(userdata)) return result;

        foreach (var account in Directory.EnumerateDirectories(userdata))
        {
            var shared = Path.Combine(account, "7", "remote", "sharedconfig.vdf");
            if (File.Exists(shared)) result.Add(shared);

            var cloud = Path.Combine(account, "config", "cloudstorage");
            if (!Directory.Exists(cloud)) continue;
            // The *.modified.json siblings are pending-change stubs, not data.
            foreach (var file in Directory.EnumerateFiles(cloud, "cloud-storage-namespace-*.json"))
                if (!file.EndsWith(".modified.json", StringComparison.OrdinalIgnoreCase))
                    result.Add(file);
        }
        return result;
    }
}
