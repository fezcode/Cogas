namespace Cogas.Models;

/// <summary>
/// The artwork a game has for Big Picture, any of which may be missing: the hero
/// banner that fills the screen, the transparent logo drawn over it, and Steam's
/// own portrait cover. Each is a local path or an http(s) URL.
/// </summary>
public sealed record HeroArt(string? Hero, string? Logo, string? Cover = null, string? Header = null)
{
    public static readonly HeroArt None = new(null, null);
}

/// <summary>
/// Finds a Steam game's hero, logo and cover. Steam's local <c>appcache\librarycache</c>
/// comes first — it is on disk for every game the client has shown, and costs no
/// download — then Steam's CDN, which has them for almost everything else.
///
/// Steam has laid the cache out three ways over the years, all of which can be on
/// one machine at once: flat files named <c>&lt;appid&gt;_library_hero.jpg</c>, a
/// per-app folder <c>&lt;appid&gt;\library_hero.jpg</c>, and that folder with the
/// files one level further down in hash-named subfolders. The per-app folder is
/// newest, so it wins; within it the plain 1x file comes before the 2x one.
/// </summary>
public static class SteamArt
{
    static readonly string[] HeroNames = { "library_hero.jpg", "library_hero_2x.jpg" };
    static readonly string[] LogoNames = { "logo.png", "logo_2x.png" };
    static readonly string[] CoverNames = { "library_600x900.jpg", "library_600x900_2x.jpg" };
    static readonly string[] HeaderNames = { "header.jpg", "library_header.jpg", "header_2x.jpg" };

    public static string HeroUrl(string appId) =>
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_hero.jpg";

    public static string HeaderUrl(string appId) =>
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/header.jpg";

    public static string LogoUrl(string appId) =>
        $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/logo.png";

    /// <summary>
    /// The art for <paramref name="appId"/>: a cached file where there is one, else
    /// the CDN address. Anything but a plain numeric appid gets nothing, since the
    /// id becomes part of a path.
    ///
    /// The cover is only ever local: the CDN's unhashed cover is what the library
    /// already shows, and newer games have moved theirs to hashed paths anyway.
    /// The local cache is the one place that knows those hashes, which is why it
    /// comes first for everything.
    /// </summary>
    public static HeroArt Resolve(string? libraryCache, string appId)
    {
        if (string.IsNullOrEmpty(appId) || !appId.All(char.IsAsciiDigit)) return HeroArt.None;
        var local = ResolveLocal(libraryCache, appId);
        return new HeroArt(local.Hero ?? HeroUrl(appId), local.Logo ?? LogoUrl(appId), local.Cover,
            local.Header ?? HeaderUrl(appId));
    }

    /// <summary>Only what the local cache holds; either may be null.</summary>
    public static HeroArt ResolveLocal(string? libraryCache, string appId)
    {
        if (string.IsNullOrEmpty(appId) || !appId.All(char.IsAsciiDigit)) return HeroArt.None;
        if (string.IsNullOrEmpty(libraryCache) || !Directory.Exists(libraryCache)) return HeroArt.None;

        var dirs = new List<string>();
        var appDir = Path.Combine(libraryCache, appId);
        if (Directory.Exists(appDir))
        {
            dirs.Add(appDir);
            try { dirs.AddRange(Directory.EnumerateDirectories(appDir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase)); }
            catch { /* an unreadable folder just means no local art */ }
        }

        string? Find(string[] names)
        {
            foreach (var dir in dirs)
                foreach (var name in names)
                {
                    var p = Path.Combine(dir, name);
                    if (File.Exists(p)) return p;
                }
            foreach (var name in names)
            {
                var p = Path.Combine(libraryCache, $"{appId}_{name}");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        return new HeroArt(Find(HeroNames), Find(LogoNames), Find(CoverNames), Find(HeaderNames));
    }
}
