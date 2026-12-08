using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Cogas.Services;

/// <summary>
/// Key/value settings on top of the database. Secrets (API keys, refresh tokens)
/// are encrypted with Windows DPAPI so they never sit on disk in plaintext.
/// </summary>
public sealed class SettingsService
{
    readonly Db _db;

    // Settings are a single small key/value table read dozens of times during
    // startup — once per property, each opening its own connection. Holding the
    // whole table in memory turns those reads into dictionary lookups; writes still
    // go straight through to the database, so the cache can never drift from it.
    //
    // Concurrent because the scan writes its timestamp from a worker thread while
    // the window reads settings on the UI thread.
    readonly ConcurrentDictionary<string, string?> _cache;

    public SettingsService(Db db)
    {
        _db = db;
        _cache = new ConcurrentDictionary<string, string?>(db.SettingsAll(), StringComparer.Ordinal);
    }

    public string? Get(string key) => _cache.TryGetValue(key, out var v) ? v : null;

    public void Set(string key, string? value)
    {
        _db.SettingSet(key, value);
        _cache[key] = value;
    }

    public string? GetSecret(string key)
    {
        var raw = Get(key);
        if (raw == null) return null;
        if (!raw.StartsWith("enc:", StringComparison.Ordinal)) return raw;
        try
        {
            var data = ProtectedData.Unprotect(
                Convert.FromBase64String(raw[4..]), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch
        {
            return null;
        }
    }

    public void SetSecret(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Set(key, null);
            return;
        }
        try
        {
            var enc = ProtectedData.Protect(
                Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
            Set(key, "enc:" + Convert.ToBase64String(enc));
        }
        catch when (!OperatingSystem.IsWindows())
        {
            Set(key, value); // no DPAPI off Windows
        }
        catch
        {
            // On Windows a secret is never written in the clear: without DPAPI it is not kept,
            // and the next start asks for it again.
            Set(key, null);
        }
    }

    /// <summary>
    /// The Store page's switcher order, as a comma-separated list of tab keys
    /// ("steam,deals"). Empty means the built-in order. The first entry is also the
    /// tab the page opens on.
    /// </summary>
    public string StoreTabOrder
    {
        get => Get("store.tab_order") ?? "";
        set => Set("store.tab_order", value);
    }

    /// <summary>Two-letter country code used for store prices.</summary>
    public string Country
    {
        get => Get("country") ?? DefaultCountry();
        set => Set("country", value);
    }

    static string DefaultCountry()
    {
        try { return RegionInfo.CurrentRegion.TwoLetterISORegionName; }
        catch { return "US"; }
    }

    public string? ItadKey { get => GetSecret("itad_key"); set => SetSecret("itad_key", value); }
    public string? RawgKey { get => GetSecret("rawg_key"); set => SetSecret("rawg_key", value); }

    /// <summary>
    /// Whether Cogas publishes its menus to the Hisashi menubar. On by default: with
    /// Hisashi not running it costs one failed pipe connect every few seconds and
    /// changes nothing on screen.
    /// </summary>
    public bool HisashiMenubar
    {
        get => Get("hisashi_menubar") != "0";
        set => Set("hisashi_menubar", value ? "1" : "0");
    }

    /// <summary>Big Picture's look: "playstation" (the default), "xbox" (the Xbox 360 blades) or "ps3" (the XMB).</summary>
    public string? BigPictureTheme
    {
        get => Get("bigpicture_theme");
        set => Set("bigpicture_theme", value);
    }

    /// <summary>How Big Picture names controller buttons: "xbox" (the default) or "playstation".</summary>
    public string? ControllerScheme
    {
        get => Get("controller_scheme");
        set => Set("controller_scheme", value);
    }

    /// <summary>Whether the sidebar's recently-played list is expanded.</summary>
    public bool RecentExpanded
    {
        get => Get("recent_expanded") != "0";
        set => Set("recent_expanded", value ? "1" : "0");
    }

    /// <summary>
    /// How wide the sidebar is, in pixels, or null when it has never been dragged.
    /// MainWindowViewModel owns the default and the bounds it is clamped to.
    /// </summary>
    public double? SidebarWidth
    {
        get => double.TryParse(Get("sidebar_width"), NumberStyles.Float,
            CultureInfo.InvariantCulture, out var w) ? w : null;
        set => Set("sidebar_width", value?.ToString("0.##", CultureInfo.InvariantCulture));
    }

    /// <summary>Whether the sidebar's collections list is expanded.</summary>
    public bool CollectionsExpanded
    {
        get => Get("collections_expanded") != "0";
        set => Set("collections_expanded", value ? "1" : "0");
    }

    /// <summary>When the installed-game scan last completed.</summary>
    public DateTime? LastLibraryScanUtc
    {
        get => ParseUtc(Get("last_library_scan"));
        set => Set("last_library_scan", value?.ToString("o"));
    }

    /// <summary>When critic and player scores last finished fetching.</summary>
    public DateTime? LastScoreSyncUtc
    {
        get => ParseUtc(Get("last_score_sync"));
        set => Set("last_score_sync", value?.ToString("o"));
    }

    static DateTime? ParseUtc(string? raw) =>
        DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var v)
            ? v.ToUniversalTime()
            : null;
    public string? SteamApiKey { get => GetSecret("steam_api_key"); set => SetSecret("steam_api_key", value); }
    public string? SteamId { get => Get("steam_id"); set => Set("steam_id", value); }
    public string? GogRefreshToken { get => GetSecret("gog_refresh"); set => SetSecret("gog_refresh", value); }
    public string? EpicRefreshToken { get => GetSecret("epic_refresh"); set => SetSecret("epic_refresh", value); }

    public string Theme
    {
        get => Get("theme") ?? "default";
        set => Set("theme", value);
    }

    public string Font
    {
        get => Get("font") ?? "neo-grotesque";
        set => Set("font", value);
    }
}
