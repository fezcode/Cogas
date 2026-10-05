using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Cogas.Models;
using Cogas.Providers;
using Cogas.ViewModels;

namespace Cogas.Services;

/// <summary>
/// Everything Big Picture can draw for one game. <see cref="Heroes"/> are
/// backdrops in order of preference — each is tried until one loads, since a
/// CDN guess can 404. Any part may be missing.
/// </summary>
public sealed record GameArt(IReadOnlyList<string> Heroes, string? Logo, string? Cover, string? Header = null)
{
    public static readonly GameArt None = new(Array.Empty<string>(), null, null);
}

/// <summary>
/// Where Big Picture finds a game's hero banner, logo and cover, best first:
/// <list type="number">
/// <item>A Steam game's own art, from Steam's local cache first — the way the
///   Hisashi Games widget does — then Steam's CDN.</item>
/// <item>An Xbox / Microsoft Store game's full-screen key art from Microsoft's catalog.</item>
/// <item>For a game from any other store, the Steam app the review lookup already
///   matched it to by title, so it gets Steam art too when Steam sells it.</item>
/// <item>The Store's smaller hero or a screenshot.</item>
/// </list>
/// A game none of these know (Battle.net, a hand-added exe) gets its exe's own
/// icon from <see cref="IconAsync"/> instead.
/// </summary>
public sealed partial class HeroArtService
{
    readonly Lazy<string?> _libraryCache;
    readonly MsStoreCatalog? _msStore;
    // Resolving walks a folder per game; browsing back and forth should not repeat it.
    readonly ConcurrentDictionary<string, HeroArt> _steam = new();
    readonly ConcurrentDictionary<string, Task<GameIcon?>> _icons = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentDictionary<string, Task<string?>> _searched = new(StringComparer.Ordinal);

    public HeroArtService(IEnumerable<IGameProvider> providers, MsStoreCatalog? msStore = null)
    {
        var steam = providers.OfType<SteamProvider>().FirstOrDefault();
        _msStore = msStore;
        // Resolved on first use: it is a registry read Big Picture may never need.
        _libraryCache = new Lazy<string?>(() =>
            steam?.InstallRoot() is { } root ? Path.Combine(root, "appcache", "librarycache") : null);
    }

    HeroArt Steam(string appId) => _steam.GetOrAdd(appId, id => SteamArt.Resolve(_libraryCache.Value, id));

    /// <param name="searchSteam">Whether a game with no Steam link yet may ask Steam's search for one.
    /// The row passes false: it asks for every game at once, and one request per
    /// title all together would trip Steam's throttle. The focused game passes true.</param>
    public async Task<GameArt> ForAsync(GameItemViewModel game, bool searchSteam = true)
    {
        var own = game.SteamAppId is { } ownId ? Steam(ownId) : null;
        var ms = own == null && StorePackage(game) is { } pfn && _msStore != null
            ? await _msStore.ArtAsync(pfn).ConfigureAwait(false)
            : MsStoreArt.None;
        var matchId = own == null
            ? AppIdFromStoreUrl(game.ReviewData?.Url) ?? (searchSteam ? await SearchSteamAsync(game.Title).ConfigureAwait(false) : null)
            : null;
        var matched = matchId != null ? Steam(matchId) : null;

        var steam = own ?? matched;
        var heroes = new List<string>();
        void Add(string? s) { if (!string.IsNullOrEmpty(s) && !heroes.Contains(s)) heroes.Add(s); }
        Add(own?.Hero);
        Add(ms.KeyArt);
        Add(matched?.Hero);
        Add(ms.Fallback);
        return new GameArt(heroes, steam?.Logo, steam?.Cover, steam?.Header);
    }

    /// <summary>The game's own Steam appid, else the one its store link points at.</summary>
    public static string? AppIdFor(GameItemViewModel game) =>
        game.SteamAppId ?? AppIdFromStoreUrl(game.ReviewData?.Url);

    public static string? AppIdFromStoreUrl(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        var m = StoreAppUrl().Match(url);
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex(@"^https?://store\.steampowered\.com/app/(\d+)(?:[/?#]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex StoreAppUrl();

    /// <summary>
    /// The Steam app with this title, when Steam sells it — asked of Steam's store
    /// search, and accepted only under the same rules the review lookup uses, so a
    /// sequel or a soundtrack never lends its art. Once per title per session; a
    /// failed request is forgotten so it can be asked again.
    /// </summary>
    Task<string?> SearchSteamAsync(string title)
    {
        var key = TitleNormalizer.Normalize(title);
        if (key.Length == 0) return Task.FromResult<string?>(null);
        return _searched.GetOrAdd(key, _ => Search());

        async Task<string?> Search()
        {
            try
            {
                var url = "https://store.steampowered.com/api/storesearch/?term=" +
                          Uri.EscapeDataString(title) + "&l=english&cc=US";
                var json = await Http.Client.GetStringAsync(url).ConfigureAwait(false);
                return SteamSearchResult.Parse(json)
                    .FirstOrDefault(r => ReviewService.IsSameGame(title, r.Name))?.AppId;
            }
            catch
            {
                _searched.TryRemove(key, out _);
                return null;
            }
        }
    }

    /// <summary>The package family name of a Store entry; Game Pass folders found without one have none.</summary>
    static string? StorePackage(GameItemViewModel game) => game.Item.Entries
        .Where(e => e.Source == GameSource.WindowsStore && e.SourceId.Contains('_') && !e.SourceId.Contains(':'))
        .Select(e => e.SourceId)
        .FirstOrDefault();

    /// <summary>
    /// The icon of the exe the game runs from — the one chosen in Launch Options, or
    /// the likeliest in its install folder. Kept for the session. Null when there is
    /// no install folder to look in, or nothing in it has an icon.
    /// </summary>
    public Task<GameIcon?> IconAsync(GameItemViewModel game)
    {
        var dir = game.InstallDirectory;
        var chosen = game.LaunchOptions.ExePath;
        if (string.IsNullOrEmpty(chosen) && string.IsNullOrEmpty(dir)) return Task.FromResult<GameIcon?>(null);
        var key = chosen ?? dir!;
        return _icons.GetOrAdd(key, k => Task.Run(() =>
        {
            var exe = !string.IsNullOrEmpty(chosen) && File.Exists(chosen)
                ? chosen
                : File.Exists(dir) ? dir : GameExecutables.Find(dir, game.Title, limit: 3).FirstOrDefault();
            var icon = exe == null ? null : ExeIcon.Load(exe);
            // A miss is not remembered: the next look at the game tries again.
            if (icon == null) _icons.TryRemove(k, out _);
            return icon;
        }));
    }
}
