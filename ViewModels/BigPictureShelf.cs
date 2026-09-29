using Cogas.Models;

namespace Cogas.ViewModels;

/// <summary>What a Big Picture tab groups its games by.</summary>
public enum ShelfKind { All, Recent, Store, Collection, Genre, NotInstalled, Search }

/// <summary>How Big Picture orders a row.</summary>
public enum BigPictureSort { Recent, Title, MostPlayed }

public static class BigPictureSorts
{
    public static string Label(this BigPictureSort sort) => sort switch
    {
        BigPictureSort.Title => "A to Z",
        BigPictureSort.MostPlayed => "Most played",
        _ => "Recent",
    };

    public static BigPictureSort Next(this BigPictureSort sort) => sort switch
    {
        BigPictureSort.Recent => BigPictureSort.Title,
        BigPictureSort.Title => BigPictureSort.MostPlayed,
        _ => BigPictureSort.Recent,
    };

    /// <summary>Remembered in settings by name, so reordering the enum never scrambles it.</summary>
    public static BigPictureSort Parse(string? value) =>
        Enum.TryParse<BigPictureSort>(value, ignoreCase: true, out var s) ? s : BigPictureSort.Recent;

    /// <summary>
    /// The games in this order, ties always broken alphabetically so a row never
    /// shuffles between two looks. "Recent" counts a play Cogas launched and one
    /// the store saw alike; "Most played" takes the larger of the store's figure
    /// and Cogas's own timing.
    /// </summary>
    public static List<GameItemViewModel> Apply(this BigPictureSort sort, IEnumerable<GameItemViewModel> games)
    {
        var byTitle = StringComparer.CurrentCultureIgnoreCase;
        return sort switch
        {
            BigPictureSort.Title => games.OrderBy(g => g.Title, byTitle).ToList(),
            BigPictureSort.MostPlayed => games.OrderByDescending(MinutesPlayed).ThenBy(g => g.Title, byTitle).ToList(),
            _ => games.OrderByDescending(LastPlayed).ThenBy(g => g.Title, byTitle).ToList(),
        };
    }

    public static DateTime LastPlayed(GameItemViewModel g)
    {
        var cogas = g.LastPlayedUtc ?? DateTime.MinValue;
        var store = g.Item.StoreLastPlayedUtc ?? DateTime.MinValue;
        return cogas > store ? cogas : store;
    }

    public static int MinutesPlayed(GameItemViewModel g) => Math.Max(g.PlaytimeMinutes ?? 0, g.Tracked.Minutes);
}

/// <summary>One tab across the top of Big Picture and the games under it, in row order.</summary>
public sealed record BigPictureShelf(string Name, ShelfKind Kind, IReadOnlyList<GameItemViewModel> Games)
{
    /// <summary>Genres go past a dozen in a big library; beyond that they stop being a shortcut.</summary>
    public const int MaxGenres = 12;

    /// <summary>
    /// The tabs: everything playable, what has been played, each store, each
    /// collection, the commonest genres, and last the games owned but not
    /// installed. A tab with nothing in it is left out, and so is one that would
    /// only repeat "All" — a single-store library needs no store tab. Every row
    /// is in <paramref name="sort"/> order except "Recently played", which is
    /// always most recent first.
    /// </summary>
    public static List<BigPictureShelf> Build(
        IEnumerable<GameItemViewModel> playable,
        IEnumerable<(long Id, string Name)> collections,
        IEnumerable<GameItemViewModel>? notInstalled = null,
        BigPictureSort sort = BigPictureSort.Recent)
    {
        var games = sort.Apply(playable);
        var shelves = new List<BigPictureShelf> { new("All", ShelfKind.All, games) };

        void Add(string name, ShelfKind kind, IEnumerable<GameItemViewModel> members)
        {
            var list = members.ToList();
            if (list.Count > 0 && list.Count < games.Count) shelves.Add(new(name, kind, list));
        }

        if (games.Count > 0)
        {
            Add("Recently played", ShelfKind.Recent, BigPictureSort.Recent.Apply(
                games.Where(g => g.LastPlayedUtc != null || g.Item.StoreLastPlayedUtc != null)));

            // Stores in the order they launch from, busiest first.
            foreach (var store in games
                         .Select(StoreOf)
                         .GroupBy(s => s)
                         .OrderByDescending(g => g.Count())
                         .ThenBy(g => g.Key.DisplayName(), StringComparer.CurrentCultureIgnoreCase)
                         .Select(g => g.Key))
                Add(store.DisplayName(), ShelfKind.Store, games.Where(g => StoreOf(g) == store));

            foreach (var (id, name) in collections)
                Add(name, ShelfKind.Collection, games.Where(g => g.CollectionIds.Contains(id)));

            foreach (var genre in games
                         .SelectMany(g => g.StoreMeta?.Genres ?? (IReadOnlyList<string>)Array.Empty<string>())
                         .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
                         .Where(g => g.Count() >= 2)
                         .OrderByDescending(g => g.Count())
                         .ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                         .Take(MaxGenres)
                         .Select(g => g.Key))
                Add(genre, ShelfKind.Genre, games.Where(g =>
                    g.StoreMeta?.Genres.Contains(genre, StringComparer.OrdinalIgnoreCase) == true));
        }

        // Not a subset of All, so it is added outright rather than through Add.
        var owned = sort.Apply(notInstalled ?? Enumerable.Empty<GameItemViewModel>());
        if (owned.Count > 0) shelves.Add(new("Not installed", ShelfKind.NotInstalled, owned));

        return shelves;
    }

    /// <summary>
    /// Games whose title matches what was typed, best first: titles that start
    /// with it, then ones with a word that does, then any that contain it. Case,
    /// punctuation and ™/® do not matter, nor do spaces — "farcry" finds "Far Cry".
    /// Within each group the order given is kept.
    /// </summary>
    public static List<GameItemViewModel> Search(IEnumerable<GameItemViewModel> games, string query)
    {
        var q = TitleNormalizer.Normalize(query);
        if (q.Length == 0) return new List<GameItemViewModel>();
        var squashed = q.Replace(" ", "");

        int Rank(GameItemViewModel g)
        {
            var t = TitleNormalizer.Normalize(g.Title);
            if (t.StartsWith(q, StringComparison.Ordinal)) return 0;
            if (t.Contains(" " + q, StringComparison.Ordinal)) return 1;
            if (t.Contains(q, StringComparison.Ordinal) || t.Replace(" ", "").Contains(squashed, StringComparison.Ordinal)) return 2;
            return -1;
        }

        return games
            .Select((g, i) => (Game: g, Rank: Rank(g), Order: i))
            .Where(x => x.Rank >= 0)
            .OrderBy(x => x.Rank).ThenBy(x => x.Order)
            .Select(x => x.Game)
            .ToList();
    }

    /// <summary>The store a game would launch through, which is the one Big Picture names.</summary>
    public static GameSource StoreOf(GameItemViewModel g) =>
        g.LaunchEntry?.Source ?? g.Item.Entries.FirstOrDefault()?.Source ?? GameSource.Custom;

    /// <summary>The store an owned, uninstalled game would install from.</summary>
    public static GameSource InstallStoreOf(GameItemViewModel g) =>
        g.Item.Entries.FirstOrDefault(e => !e.Installed && StoreLinks.InstallUriFor(e) != null)?.Source
        ?? g.Item.Entries.FirstOrDefault()?.Source ?? GameSource.Custom;
}
