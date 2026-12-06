using Cogas.Models;
using Microsoft.Data.Sqlite;

namespace Cogas.Services;

/// <summary>One game Cogas has launched, and when it last did.</summary>
public sealed record LaunchRow(string TitleNorm, string Title, string LastLaunchUtc, int LaunchCount, string? EntryKey = null);

/// <summary>What Microsoft's catalog says about one installed package.</summary>
public sealed record MsStoreCatalogRow(
    string Pfn,
    string? ProductId,
    string? Title,
    bool IsGame,
    string? CoverUrl);

/// <summary>
/// One game a storefront says the account owns, plus whatever playtime that store
/// reports. Playtime fields are null when the store offers none.
/// </summary>
public sealed record OwnedRow(
    GameSource Source,
    string Id,
    string Title,
    string? Cover,
    int? PlaytimeMinutes,
    int? Playtime2WeeksMinutes,
    DateTime? StoreLastPlayedUtc);

/// <summary>One cached review lookup: critic aggregate plus Steam's user-review summary.</summary>
public sealed record ReviewRow(
    int? CriticScore,
    string? CriticSource,
    string? CriticUrl,
    int? PositivePercent,
    string? ScoreDesc,
    string? Url,
    string? UpdatedUtc);

/// <summary>Cached storefront metadata for one game, keyed by normalized title.</summary>
public sealed record StoreMetaRow(
    decimal? Price,
    string? Currency,
    int DiscountPercent,
    bool IsFree,
    IReadOnlyList<string> Genres,
    string? ReleaseDate);

public sealed record WishlistRow(
    string ItadId,
    string Title,
    decimal? Target,
    decimal? LastPrice,
    string? LastShop,
    int? LastCut,
    decimal? HistoryLow,
    bool AtTarget);

/// <summary>All local persistence: settings, custom games, owned-library cache, wishlist.</summary>
public sealed class Db
{
    readonly string _connString;

    public Db(string path)
    {
        _connString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
        using var c = Open();
        Exec(c, """
            CREATE TABLE IF NOT EXISTS settings(
                key TEXT PRIMARY KEY,
                value TEXT);
            -- cover_path holds a cover reference (see cover_overrides below); rows
            -- from before 0.14 hold the path the user picked, which was never copied.
            CREATE TABLE IF NOT EXISTS custom_games(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                title TEXT NOT NULL,
                exe_path TEXT NOT NULL,
                args TEXT,
                cover_path TEXT);
            CREATE TABLE IF NOT EXISTS owned_cache(
                source TEXT NOT NULL,
                source_id TEXT NOT NULL,
                title TEXT NOT NULL,
                cover_url TEXT,
                PRIMARY KEY(source, source_id));
            CREATE TABLE IF NOT EXISTS wishlist(
                itad_id TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                target_price REAL,
                last_price REAL,
                last_shop TEXT,
                last_cut INTEGER,
                history_low REAL,
                at_target INTEGER NOT NULL DEFAULT 0,
                added_utc TEXT NOT NULL);
            -- Only records launches Cogas performed: it has no way to see a game
            -- started from Steam or the Xbox app directly.
            CREATE TABLE IF NOT EXISTS launch_log(
                title_norm TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                last_launch_utc TEXT NOT NULL,
                launch_count INTEGER NOT NULL DEFAULT 0);
            -- One id per game across stores, for Guides. Keyed by store listing
            -- ("Steam:1145360"); the value is wd:Q… or local:<uuid>. No guide content
            -- lives in this database: the vault folder is the truth.
            CREATE TABLE IF NOT EXISTS game_ids(
                entry_key TEXT PRIMARY KEY,
                game_id TEXT NOT NULL,
                resolved_utc TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS collections(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                created_utc TEXT NOT NULL);
            -- Membership keys on normalized title, like cover overrides, so a game
            -- stays in its collections across rescans and however many stores sell it.
            CREATE TABLE IF NOT EXISTS collection_games(
                collection_id INTEGER NOT NULL,
                title_norm TEXT NOT NULL,
                added_utc TEXT NOT NULL,
                PRIMARY KEY(collection_id, title_norm));
            -- cover_path is a cover reference: a cogas-cover:// id into cover_images
            -- for anything set since 0.14, or the path of a copied file before that
            -- (moved into cover_images on the next start if the file still exists).
            CREATE TABLE IF NOT EXISTS cover_overrides(
                title_norm TEXT PRIMARY KEY,
                cover_path TEXT NOT NULL,
                set_utc TEXT NOT NULL);
            -- User-chosen cover art, bytes and all. Living in the database means a
            -- cover survives its original file being moved or deleted, and travels
            -- with cogas.db. Referenced from cover_overrides and custom_games.
            CREATE TABLE IF NOT EXISTS cover_images(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                ext TEXT NOT NULL,
                bytes BLOB NOT NULL,
                added_utc TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS msstore_catalog(
                pfn TEXT PRIMARY KEY,
                product_id TEXT,
                title TEXT,
                is_game INTEGER NOT NULL,
                cover_url TEXT,
                checked_utc TEXT NOT NULL);
            -- What the storefront says about a game beyond its score: price, genres,
            -- release date. Filled from the same appdetails response the review lookup
            -- already fetches, so it costs no extra request.
            -- One Steam store page, cached whole as the raw appdetails response so a
            -- richer render later needs no schema change. Keyed by appid + country
            -- because price and availability are regional.
            CREATE TABLE IF NOT EXISTS steam_store_page(
                app_id TEXT NOT NULL,
                country TEXT NOT NULL,
                payload TEXT NOT NULL,
                updated_utc TEXT NOT NULL,
                PRIMARY KEY(app_id, country));
            -- Achievement standing per Steam appid. Fetched only when a game's details
            -- are opened, never in bulk: it is one keyed request per game.
            CREATE TABLE IF NOT EXISTS achievements(
                app_id TEXT PRIMARY KEY,
                unlocked INTEGER NOT NULL,
                total INTEGER NOT NULL,
                payload TEXT,
                updated_utc TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS store_meta(
                title_norm TEXT PRIMARY KEY,
                price REAL,
                currency TEXT,
                discount_percent INTEGER NOT NULL DEFAULT 0,
                is_free INTEGER NOT NULL DEFAULT 0,
                genres TEXT,
                release_date TEXT,
                updated_utc TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS review_scores(
                title_norm TEXT PRIMARY KEY,
                metascore INTEGER,
                positive_percent INTEGER,
                score_desc TEXT,
                source TEXT,
                url TEXT,
                updated_utc TEXT);
            -- Sessions Cogas measured itself, by watching the game's process after a
            -- launch. Complements launch_log (which only knows THAT a launch happened)
            -- and store playtimes (which only cover the store that reported them).
            CREATE TABLE IF NOT EXISTS play_sessions(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                title_norm TEXT NOT NULL,
                started_utc TEXT NOT NULL,
                minutes INTEGER NOT NULL);
            -- Launch parameters the user set, per platform entry rather than per
            -- merged title: the Steam copy and the GOG copy of a game are started by
            -- different routes and want different arguments. exe_path is filled only
            -- for platforms whose launch URI has nowhere to put arguments (Ubisoft,
            -- Epic, packaged apps) — see LaunchPlan.
            CREATE TABLE IF NOT EXISTS game_sizes(
                path TEXT PRIMARY KEY,
                bytes INTEGER NOT NULL,
                measured_utc TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS launch_options(
                source TEXT NOT NULL,
                source_id TEXT NOT NULL,
                exe_path TEXT,
                args TEXT,
                updated_utc TEXT NOT NULL,
                PRIMARY KEY(source, source_id));
            """);

        // Columns added after the first release. SQLite has no "ADD COLUMN IF NOT
        // EXISTS", so each is added only when PRAGMA says it is missing.
        EnsureColumn(c, "review_scores", "critic_score", "INTEGER");
        EnsureColumn(c, "review_scores", "critic_source", "TEXT");
        EnsureColumn(c, "review_scores", "critic_url", "TEXT");
        // Playtime as the STORE reports it, which is a different thing from launch_log
        // above: that records only what Cogas started, this records what the storefront
        // knows. Deliberately not Steam-named — other stores may fill it later.
        EnsureColumn(c, "owned_cache", "playtime_minutes", "INTEGER");
        EnsureColumn(c, "owned_cache", "playtime_2weeks_minutes", "INTEGER");
        EnsureColumn(c, "owned_cache", "store_last_played_utc", "TEXT");
        // Which store listing the last launch used ("Steam:1145360"), so a new guide can
        // say where the game was being played. Rows from before this are null.
        EnsureColumn(c, "launch_log", "entry_key", "TEXT");
    }

    static void EnsureColumn(SqliteConnection c, string table, string column, string type)
    {
        using var check = c.CreateCommand();
        check.CommandText = $"PRAGMA table_info({table})";
        using (var r = check.ExecuteReader())
        {
            while (r.Read())
                if (string.Equals(r.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return;
        }
        Exec(c, $"ALTER TABLE {table} ADD COLUMN {column} {type}");
    }

    SqliteConnection Open()
    {
        var c = new SqliteConnection(_connString);
        c.Open();
        return c;
    }

    static void Exec(SqliteConnection c, string sql, params (string Name, object? Value)[] args)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    void Exec(string sql, params (string Name, object? Value)[] args)
    {
        using var c = Open();
        Exec(c, sql, args);
    }

    List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params (string Name, object? Value)[] args)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }

    static string? Str(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    static decimal? Dec(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : (decimal)r.GetDouble(i);
    static int? Int(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);

    static DateTime? Utc(SqliteDataReader r, int i) =>
        !r.IsDBNull(i) && DateTime.TryParse(r.GetString(i), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind, out var v)
            ? v.ToUniversalTime()
            : null;

    // ---- measured play sessions ----

    public void SessionAdd(string titleNorm, DateTime startedUtc, int minutes) =>
        Exec("INSERT INTO play_sessions(title_norm, started_utc, minutes) VALUES ($t, $s, $m)",
            ("$t", titleNorm), ("$s", startedUtc.ToString("o")), ("$m", minutes));

    /// <summary>Total measured minutes and session count per normalized title.</summary>
    public Dictionary<string, (int Minutes, int Sessions)> SessionTotals() =>
        Query("SELECT title_norm, SUM(minutes), COUNT(*) FROM play_sessions GROUP BY title_norm",
                r => (Key: r.GetString(0), Minutes: r.GetInt32(1), Sessions: r.GetInt32(2)))
            .ToDictionary(x => x.Key, x => (x.Minutes, x.Sessions), StringComparer.Ordinal);

    // ---- measured install sizes ----

    /// <summary>A folder's measured size and when it was measured, keyed by its normalised path.</summary>
    public (long Bytes, DateTime MeasuredUtc)? GameSizeGet(string path) =>
        Query("SELECT bytes, measured_utc FROM game_sizes WHERE path = $p",
                r => (Bytes: r.GetInt64(0), Measured: Utc(r, 1)), ("$p", path))
            .Where(x => x.Measured != null)
            .Select(x => ((long, DateTime)?)(x.Bytes, x.Measured!.Value))
            .FirstOrDefault();

    public void GameSizeSet(string path, long bytes, DateTime measuredUtc) =>
        Exec("INSERT INTO game_sizes(path, bytes, measured_utc) VALUES ($p, $b, $m) " +
             "ON CONFLICT(path) DO UPDATE SET bytes = $b, measured_utc = $m",
            ("$p", path), ("$b", bytes), ("$m", measuredUtc.ToString("o")));

    // ---- launch options ----

    /// <summary>Every entry that has options, keyed like <see cref="GameEntry.Key"/>.</summary>
    public Dictionary<string, LaunchOptions> LaunchOptionsAll() =>
        Query("SELECT source, source_id, exe_path, args FROM launch_options",
                r => (Key: $"{r.GetString(0)}:{r.GetString(1)}",
                      Options: new LaunchOptions(Str(r, 2), Str(r, 3))))
            .ToDictionary(x => x.Key, x => x.Options, StringComparer.Ordinal);

    /// <summary>Stores the options, or drops the row when both fields are blank.</summary>
    public void LaunchOptionsSet(GameSource source, string sourceId, LaunchOptions options)
    {
        var clean = options.Trimmed();
        if (clean.IsEmpty)
        {
            LaunchOptionsClear(source, sourceId);
            return;
        }
        Exec("""
            INSERT INTO launch_options(source, source_id, exe_path, args, updated_utc)
            VALUES(@s, @i, @e, @a, @u)
            ON CONFLICT(source, source_id)
            DO UPDATE SET exe_path=@e, args=@a, updated_utc=@u
            """,
            ("@s", source.ToString()), ("@i", sourceId),
            ("@e", clean.ExePath), ("@a", clean.Args), ("@u", DateTime.UtcNow.ToString("o")));
    }

    public void LaunchOptionsClear(GameSource source, string sourceId) => Exec(
        "DELETE FROM launch_options WHERE source=@s AND source_id=@i",
        ("@s", source.ToString()), ("@i", sourceId));

    // ---- settings ----

    public string? SettingGet(string key) =>
        Query("SELECT value FROM settings WHERE key=@k", r => Str(r, 0), ("@k", key)).FirstOrDefault();

    /// <summary>
    /// Every setting in one read. Startup used to fetch these one key at a time,
    /// each opening its own connection; there are a few dozen of them and they were
    /// all on the launch path.
    /// </summary>
    public Dictionary<string, string?> SettingsAll() => Query(
            "SELECT key,value FROM settings", r => (Key: r.GetString(0), Value: Str(r, 1)))
        .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);

    public void SettingSet(string key, string? value) =>
        Exec("INSERT INTO settings(key,value) VALUES(@k,@v) ON CONFLICT(key) DO UPDATE SET value=@v",
            ("@k", key), ("@v", value));

    // ---- custom (non-store) games ----

    public List<CustomGame> CustomAll() => Query(
        "SELECT id,title,exe_path,args,cover_path FROM custom_games ORDER BY title",
        r => new CustomGame
        {
            Id = r.GetInt64(0),
            Title = r.GetString(1),
            ExePath = r.GetString(2),
            Args = Str(r, 3),
            CoverPath = Str(r, 4),
        });

    public void CustomAdd(CustomGame g) => Exec(
        "INSERT INTO custom_games(title,exe_path,args,cover_path) VALUES(@t,@e,@a,@c)",
        ("@t", g.Title), ("@e", g.ExePath), ("@a", g.Args), ("@c", g.CoverPath));

    public void CustomSetCover(long id, string? cover) => Exec(
        "UPDATE custom_games SET cover_path=@c WHERE id=@i", ("@c", cover), ("@i", id));

    /// <summary>Deletes the game and, if its cover lived in the database, the cover too.</summary>
    public void CustomRemove(long id)
    {
        var cover = Query("SELECT cover_path FROM custom_games WHERE id=@i", r => Str(r, 0), ("@i", id))
            .FirstOrDefault();
        Exec("DELETE FROM custom_games WHERE id=@i", ("@i", id));
        if (CoverRef.TryParse(cover, out var imageId)) CoverImageRemove(imageId);
    }

    // ---- owned-library cache ----

    public List<OwnedRow> OwnedAll() => Query(
        "SELECT source,source_id,title,cover_url,playtime_minutes,playtime_2weeks_minutes,store_last_played_utc " +
        "FROM owned_cache",
        r => new OwnedRow(
            Enum.Parse<GameSource>(r.GetString(0)), r.GetString(1), r.GetString(2), Str(r, 3),
            Int(r, 4), Int(r, 5), Utc(r, 6)));

    public void OwnedReplace(GameSource source, IEnumerable<OwnedRow> items)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        Exec(c, "DELETE FROM owned_cache WHERE source=@s", ("@s", source.ToString()));
        foreach (var row in items)
            Exec(c,
                "INSERT OR REPLACE INTO owned_cache" +
                "(source,source_id,title,cover_url,playtime_minutes,playtime_2weeks_minutes,store_last_played_utc) " +
                "VALUES(@s,@i,@t,@c,@p,@p2,@l)",
                ("@s", source.ToString()), ("@i", row.Id), ("@t", row.Title), ("@c", row.Cover),
                ("@p", row.PlaytimeMinutes), ("@p2", row.Playtime2WeeksMinutes),
                ("@l", row.StoreLastPlayedUtc?.ToString("o")));
        tx.Commit();
    }

    /// <summary>Convenience for stores that report ownership but no playtime.</summary>
    public void OwnedReplace(GameSource source, IEnumerable<(string Id, string Title, string? Cover)> items) =>
        OwnedReplace(source, items.Select(i => new OwnedRow(source, i.Id, i.Title, i.Cover, null, null, null)));

    // ---- Steam store pages ----

    public (string Payload, DateTime? UpdatedUtc)? StorePageGet(string appId, string country) => Query(
        "SELECT payload,updated_utc FROM steam_store_page WHERE app_id=@a AND country=@c",
        r => (r.GetString(0), Utc(r, 1)),
        ("@a", appId), ("@c", country)).Cast<(string, DateTime?)?>().FirstOrDefault();

    public void StorePageSet(string appId, string country, string payload) => Exec(
        "INSERT INTO steam_store_page(app_id,country,payload,updated_utc) VALUES(@a,@c,@p,@d) " +
        "ON CONFLICT(app_id,country) DO UPDATE SET payload=@p,updated_utc=@d",
        ("@a", appId), ("@c", country), ("@p", payload), ("@d", DateTime.UtcNow.ToString("o")));

    // ---- achievements ----

    public (int Unlocked, int Total, string? Payload, DateTime? UpdatedUtc)? AchievementsGet(string appId) => Query(
        "SELECT unlocked,total,payload,updated_utc FROM achievements WHERE app_id=@a",
        r => (r.GetInt32(0), r.GetInt32(1), Str(r, 2), Utc(r, 3)),
        ("@a", appId)).Cast<(int, int, string?, DateTime?)?>().FirstOrDefault();

    public void AchievementsSet(string appId, int unlocked, int total, string? payload) => Exec(
        "INSERT INTO achievements(app_id,unlocked,total,payload,updated_utc) VALUES(@a,@u,@t,@p,@d) " +
        "ON CONFLICT(app_id) DO UPDATE SET unlocked=@u,total=@t,payload=@p,updated_utc=@d",
        ("@a", appId), ("@u", unlocked), ("@t", total), ("@p", payload),
        ("@d", DateTime.UtcNow.ToString("o")));

    // ---- store metadata ----

    public StoreMetaRow? StoreMetaGet(string titleNorm) => Query(
        "SELECT price,currency,discount_percent,is_free,genres,release_date FROM store_meta WHERE title_norm=@t",
        r => new StoreMetaRow(
            Dec(r, 0), Str(r, 1), r.GetInt32(2), r.GetInt32(3) != 0,
            SplitGenres(Str(r, 4)), Str(r, 5)),
        ("@t", titleNorm)).FirstOrDefault();

    public void StoreMetaSet(string titleNorm, StoreMetaRow row) => Exec(
        "INSERT INTO store_meta(title_norm,price,currency,discount_percent,is_free,genres,release_date,updated_utc) " +
        "VALUES(@t,@p,@c,@d,@f,@g,@r,@u) ON CONFLICT(title_norm) DO UPDATE SET " +
        "price=@p,currency=@c,discount_percent=@d,is_free=@f,genres=@g,release_date=@r,updated_utc=@u",
        ("@t", titleNorm),
        ("@p", row.Price == null ? null : (object)(double)row.Price.Value),
        ("@c", row.Currency), ("@d", row.DiscountPercent), ("@f", row.IsFree ? 1 : 0),
        // Genres are a short display list, never queried on, so one delimited column
        // beats a join table here.
        ("@g", row.Genres.Count > 0 ? string.Join("|", row.Genres) : null),
        ("@r", row.ReleaseDate), ("@u", DateTime.UtcNow.ToString("o")));

    /// <summary>Every cached price, for totalling a backlog without a per-game lookup.</summary>
    public List<(string TitleNorm, decimal Price, string? Currency)> StoreMetaPrices() => Query(
        "SELECT title_norm,price,currency FROM store_meta WHERE price IS NOT NULL AND is_free=0",
        r => (r.GetString(0), (decimal)r.GetDouble(1), Str(r, 2)));

    static IReadOnlyList<string> SplitGenres(string? raw) =>
        string.IsNullOrEmpty(raw) ? Array.Empty<string>() : raw.Split('|', StringSplitOptions.RemoveEmptyEntries);

    // ---- wishlist ----

    public List<WishlistRow> WishlistAll() => Query(
        "SELECT itad_id,title,target_price,last_price,last_shop,last_cut,history_low,at_target FROM wishlist ORDER BY title",
        r => new WishlistRow(r.GetString(0), r.GetString(1), Dec(r, 2), Dec(r, 3), Str(r, 4), Int(r, 5), Dec(r, 6), r.GetInt32(7) != 0));

    public void WishlistAdd(string itadId, string title) => Exec(
        "INSERT OR IGNORE INTO wishlist(itad_id,title,added_utc) VALUES(@i,@t,@d)",
        ("@i", itadId), ("@t", title), ("@d", DateTime.UtcNow.ToString("o")));

    public void WishlistRemove(string itadId) => Exec("DELETE FROM wishlist WHERE itad_id=@i", ("@i", itadId));

    public void WishlistSetTarget(string itadId, decimal? target) => Exec(
        "UPDATE wishlist SET target_price=@p WHERE itad_id=@i",
        ("@i", itadId), ("@p", target == null ? null : (object)(double)target.Value));

    public void WishlistUpdatePrice(string itadId, decimal? price, string? shop, int? cut, decimal? historyLow, bool atTarget) => Exec(
        "UPDATE wishlist SET last_price=@p,last_shop=@s,last_cut=@c,history_low=@h,at_target=@a WHERE itad_id=@i",
        ("@i", itadId),
        ("@p", price == null ? null : (object)(double)price.Value),
        ("@s", shop),
        ("@c", cut),
        ("@h", historyLow == null ? null : (object)(double)historyLow.Value),
        ("@a", atTarget ? 1 : 0));

    // ---- review scores ----

    public ReviewRow? ReviewGet(string titleNorm) => Query(
        """
        SELECT critic_score, critic_source, critic_url, positive_percent, score_desc, url, updated_utc
        FROM review_scores WHERE title_norm=@t
        """,
        r => new ReviewRow(Int(r, 0), Str(r, 1), Str(r, 2), Int(r, 3), Str(r, 4), Str(r, 5), Str(r, 6)),
        ("@t", titleNorm)).FirstOrDefault();

    public void ReviewSet(ReviewRow row, string titleNorm) => Exec(
        """
        INSERT INTO review_scores(title_norm, critic_score, critic_source, critic_url,
                                  positive_percent, score_desc, url, updated_utc)
        VALUES(@t, @cs, @csrc, @curl, @p, @d, @u, @now)
        ON CONFLICT(title_norm) DO UPDATE SET critic_score=@cs, critic_source=@csrc, critic_url=@curl,
                                              positive_percent=@p, score_desc=@d, url=@u, updated_utc=@now
        """,
        ("@t", titleNorm),
        ("@cs", row.CriticScore),
        ("@csrc", row.CriticSource),
        ("@curl", row.CriticUrl),
        ("@p", row.PositivePercent),
        ("@d", row.ScoreDesc),
        ("@u", row.Url),
        ("@now", DateTime.UtcNow.ToString("o")));

    /// <summary>Drops every cached review score so the next scan re-fetches them.</summary>
    public void ReviewClear() => Exec("DELETE FROM review_scores");

    // ---- launch history ----

    public void LaunchRecord(string titleNorm, string title, string? entryKey = null) => Exec(
        """
        INSERT INTO launch_log(title_norm, title, last_launch_utc, launch_count, entry_key)
        VALUES(@t, @d, @now, 1, @k)
        ON CONFLICT(title_norm) DO UPDATE SET
            title = @d,
            last_launch_utc = @now,
            launch_count = launch_count + 1,
            entry_key = COALESCE(@k, entry_key)
        """,
        ("@t", titleNorm), ("@d", title), ("@now", DateTime.UtcNow.ToString("o")), ("@k", entryKey));

    public List<LaunchRow> LaunchHistory(int limit = 200) => Query(
        """
        SELECT title_norm, title, last_launch_utc, launch_count, entry_key
        FROM launch_log ORDER BY last_launch_utc DESC LIMIT @n
        """,
        r => new LaunchRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt32(3), Str(r, 4)),
        ("@n", limit));

    /// <summary>The store listing the game was last launched through, when Cogas knows.</summary>
    public string? LaunchEntryKey(string titleNorm) => Query(
        "SELECT entry_key FROM launch_log WHERE title_norm=@t", r => Str(r, 0), ("@t", titleNorm)).FirstOrDefault();

    public void LaunchClear() => Exec("DELETE FROM launch_log");

    // ---- game ids ----

    public (string GameId, DateTime ResolvedUtc)? GameIdGet(string entryKey) => Query(
        "SELECT game_id, resolved_utc FROM game_ids WHERE entry_key=@k",
        r => ((string, DateTime)?)(r.GetString(0), Utc(r, 1) ?? DateTime.MinValue), ("@k", entryKey)).FirstOrDefault();

    public void GameIdSet(string entryKey, string gameId, DateTime resolvedUtc) => Exec(
        """
        INSERT INTO game_ids(entry_key, game_id, resolved_utc) VALUES(@k, @g, @u)
        ON CONFLICT(entry_key) DO UPDATE SET game_id = @g, resolved_utc = @u
        """,
        ("@k", entryKey), ("@g", gameId), ("@u", resolvedUtc.ToUniversalTime().ToString("o")));

    public void GameIdRemove(string entryKey) => Exec("DELETE FROM game_ids WHERE entry_key=@k", ("@k", entryKey));

    // ---- collections ----

    public List<(long Id, string Name)> CollectionsAll() => Query(
        "SELECT id, name FROM collections ORDER BY name COLLATE NOCASE",
        r => (r.GetInt64(0), r.GetString(1)));

    public long CollectionCreate(string name)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText =
            "INSERT INTO collections(name, created_utc) VALUES(@n, @d); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("@n", name);
        cmd.Parameters.AddWithValue("@d", DateTime.UtcNow.ToString("o"));
        return (long)(cmd.ExecuteScalar() ?? 0L);
    }

    public void CollectionRename(long id, string name) =>
        Exec("UPDATE collections SET name=@n WHERE id=@i", ("@i", id), ("@n", name));

    public void CollectionDelete(long id)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        Exec(c, "DELETE FROM collection_games WHERE collection_id=@i", ("@i", id));
        Exec(c, "DELETE FROM collections WHERE id=@i", ("@i", id));
        tx.Commit();
    }

    /// <summary>Every membership pair, for building the in-memory view after a scan.</summary>
    public List<(long CollectionId, string TitleNorm)> CollectionMemberships() => Query(
        "SELECT collection_id, title_norm FROM collection_games",
        r => (r.GetInt64(0), r.GetString(1)));

    public void CollectionAddGame(long id, string titleNorm) => Exec(
        "INSERT OR IGNORE INTO collection_games(collection_id, title_norm, added_utc) VALUES(@i, @t, @d)",
        ("@i", id), ("@t", titleNorm), ("@d", DateTime.UtcNow.ToString("o")));

    /// <summary>
    /// Files many games at once, under one transaction and one prepared statement.
    /// A first Steam import writes a few hundred memberships, and committing each on
    /// its own is the difference between a visible freeze and no wait at all.
    /// </summary>
    public void CollectionAddGames(IReadOnlyCollection<(long CollectionId, string TitleNorm)> rows)
    {
        if (rows.Count == 0) return;

        using var c = Open();
        using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand();
        cmd.CommandText =
            "INSERT OR IGNORE INTO collection_games(collection_id, title_norm, added_utc) VALUES(@i, @t, @d)";
        var id = cmd.Parameters.Add("@i", SqliteType.Integer);
        var title = cmd.Parameters.Add("@t", SqliteType.Text);
        cmd.Parameters.AddWithValue("@d", DateTime.UtcNow.ToString("o"));

        foreach (var (collectionId, titleNorm) in rows)
        {
            id.Value = collectionId;
            title.Value = titleNorm;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public void CollectionRemoveGame(long id, string titleNorm) => Exec(
        "DELETE FROM collection_games WHERE collection_id=@i AND title_norm=@t",
        ("@i", id), ("@t", titleNorm));

    // ---- custom cover art ----

    /// <summary>Every override, keyed by normalized title.</summary>
    public Dictionary<string, string> CoverOverridesAll() => Query(
        "SELECT title_norm, cover_path FROM cover_overrides",
        r => (Key: r.GetString(0), Path: r.GetString(1)))
        .ToDictionary(x => x.Key, x => x.Path, StringComparer.Ordinal);

    public string? CoverOverrideGet(string titleNorm) => Query(
        "SELECT cover_path FROM cover_overrides WHERE title_norm=@t",
        r => r.GetString(0), ("@t", titleNorm)).FirstOrDefault();

    public void CoverOverrideSet(string titleNorm, string coverPath) => Exec(
        """
        INSERT INTO cover_overrides(title_norm, cover_path, set_utc) VALUES(@t, @p, @now)
        ON CONFLICT(title_norm) DO UPDATE SET cover_path=@p, set_utc=@now
        """,
        ("@t", titleNorm), ("@p", coverPath), ("@now", DateTime.UtcNow.ToString("o")));

    public void CoverOverrideRemove(string titleNorm) =>
        Exec("DELETE FROM cover_overrides WHERE title_norm=@t", ("@t", titleNorm));

    // ---- stored cover images ----

    /// <summary>Keeps one image's bytes and returns the id a <see cref="CoverRef"/> names.</summary>
    public long CoverImageAdd(string ext, byte[] bytes)
    {
        using var c = Open();
        Exec(c, "INSERT INTO cover_images(ext, bytes, added_utc) VALUES(@e, @b, @now)",
            ("@e", ext), ("@b", bytes), ("@now", DateTime.UtcNow.ToString("o")));
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT last_insert_rowid()";
        return (long)cmd.ExecuteScalar()!;
    }

    public byte[]? CoverImageGet(long id) => Query(
        "SELECT bytes FROM cover_images WHERE id=@i",
        r => r.GetFieldValue<byte[]>(0), ("@i", id)).FirstOrDefault();

    public void CoverImageRemove(long id) =>
        Exec("DELETE FROM cover_images WHERE id=@i", ("@i", id));

    // ---- Microsoft Store catalog cache ----

    public MsStoreCatalogRow? MsCatalogGet(string pfn) => Query(
        "SELECT pfn, product_id, title, is_game, cover_url FROM msstore_catalog WHERE pfn=@p",
        r => new MsStoreCatalogRow(r.GetString(0), Str(r, 1), Str(r, 2), r.GetInt32(3) != 0, Str(r, 4)),
        ("@p", pfn)).FirstOrDefault();

    public void MsCatalogSet(MsStoreCatalogRow row) => Exec(
        """
        INSERT INTO msstore_catalog(pfn, product_id, title, is_game, cover_url, checked_utc)
        VALUES(@p, @i, @t, @g, @c, @now)
        ON CONFLICT(pfn) DO UPDATE SET product_id=@i, title=@t, is_game=@g, cover_url=@c, checked_utc=@now
        """,
        ("@p", row.Pfn), ("@i", row.ProductId), ("@t", row.Title),
        ("@g", row.IsGame ? 1 : 0), ("@c", row.CoverUrl),
        ("@now", DateTime.UtcNow.ToString("o")));

    public void MsCatalogClear() => Exec("DELETE FROM msstore_catalog");

    public string DbPath => new SqliteConnectionStringBuilder(_connString).DataSource;
}
