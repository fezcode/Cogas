using Cogas.Models;
using Microsoft.Data.Sqlite;

namespace Cogas.Services;

/// <summary>One game Cogas has launched, and when it last did.</summary>
public sealed record LaunchRow(string TitleNorm, string Title, string LastLaunchUtc, int LaunchCount);

/// <summary>What Microsoft's catalog says about one installed package.</summary>
public sealed record MsStoreCatalogRow(
    string Pfn,
    string? ProductId,
    string? Title,
    bool IsGame,
    string? CoverUrl);

/// <summary>One cached review lookup: critic aggregate plus Steam's user-review summary.</summary>
public sealed record ReviewRow(
    int? CriticScore,
    string? CriticSource,
    string? CriticUrl,
    int? PositivePercent,
    string? ScoreDesc,
    string? Url,
    string? UpdatedUtc);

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
            CREATE TABLE IF NOT EXISTS cover_overrides(
                title_norm TEXT PRIMARY KEY,
                cover_path TEXT NOT NULL,
                set_utc TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS msstore_catalog(
                pfn TEXT PRIMARY KEY,
                product_id TEXT,
                title TEXT,
                is_game INTEGER NOT NULL,
                cover_url TEXT,
                checked_utc TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS review_scores(
                title_norm TEXT PRIMARY KEY,
                metascore INTEGER,
                positive_percent INTEGER,
                score_desc TEXT,
                source TEXT,
                url TEXT,
                updated_utc TEXT);
            """);

        // Columns added after the first release. SQLite has no "ADD COLUMN IF NOT
        // EXISTS", so each is added only when PRAGMA says it is missing.
        EnsureColumn(c, "review_scores", "critic_score", "INTEGER");
        EnsureColumn(c, "review_scores", "critic_source", "TEXT");
        EnsureColumn(c, "review_scores", "critic_url", "TEXT");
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

    // ---- settings ----

    public string? SettingGet(string key) =>
        Query("SELECT value FROM settings WHERE key=@k", r => Str(r, 0), ("@k", key)).FirstOrDefault();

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

    public void CustomRemove(long id) => Exec("DELETE FROM custom_games WHERE id=@i", ("@i", id));

    // ---- owned-library cache ----

    public List<(GameSource Source, string Id, string Title, string? Cover)> OwnedAll() => Query(
        "SELECT source,source_id,title,cover_url FROM owned_cache",
        r => (Enum.Parse<GameSource>(r.GetString(0)), r.GetString(1), r.GetString(2), Str(r, 3)));

    public void OwnedReplace(GameSource source, IEnumerable<(string Id, string Title, string? Cover)> items)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        Exec(c, "DELETE FROM owned_cache WHERE source=@s", ("@s", source.ToString()));
        foreach (var (id, title, cover) in items)
            Exec(c, "INSERT OR REPLACE INTO owned_cache(source,source_id,title,cover_url) VALUES(@s,@i,@t,@c)",
                ("@s", source.ToString()), ("@i", id), ("@t", title), ("@c", cover));
        tx.Commit();
    }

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

    public void LaunchRecord(string titleNorm, string title) => Exec(
        """
        INSERT INTO launch_log(title_norm, title, last_launch_utc, launch_count)
        VALUES(@t, @d, @now, 1)
        ON CONFLICT(title_norm) DO UPDATE SET
            title = @d,
            last_launch_utc = @now,
            launch_count = launch_count + 1
        """,
        ("@t", titleNorm), ("@d", title), ("@now", DateTime.UtcNow.ToString("o")));

    public List<LaunchRow> LaunchHistory(int limit = 200) => Query(
        """
        SELECT title_norm, title, last_launch_utc, launch_count
        FROM launch_log ORDER BY last_launch_utc DESC LIMIT @n
        """,
        r => new LaunchRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt32(3)),
        ("@n", limit));

    public void LaunchClear() => Exec("DELETE FROM launch_log");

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
