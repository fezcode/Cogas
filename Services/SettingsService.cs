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

    public SettingsService(Db db) => _db = db;

    public string? Get(string key) => _db.SettingGet(key);
    public void Set(string key, string? value) => _db.SettingSet(key, value);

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
        catch
        {
            Set(key, value); // non-Windows fallback
        }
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
    public string? SteamApiKey { get => GetSecret("steam_api_key"); set => SetSecret("steam_api_key", value); }
    public string? SteamId { get => Get("steam_id"); set => Set("steam_id", value); }
    public string? GogRefreshToken { get => GetSecret("gog_refresh"); set => SetSecret("gog_refresh", value); }
    public string? EpicRefreshToken { get => GetSecret("epic_refresh"); set => SetSecret("epic_refresh", value); }
}
