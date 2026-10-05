namespace Cogas.Services;

/// <summary>
/// How much disk an installed game takes, for the games whose store does not say.
/// Steam, Epic and the Microsoft Store report a size with the install; Ubisoft,
/// Battle.net, GOG, EA and hand-added games do not, so their install folder is
/// walked and added up. That walk can take seconds on a large game, so it runs off
/// the UI thread, one folder at a time, and the answer is kept in the database:
/// opening the Storage page again costs nothing, and a measurement is only redone
/// once it is a week old or when asked.
/// </summary>
public sealed class GameSizeService
{
    public static readonly TimeSpan FreshFor = TimeSpan.FromDays(7);

    readonly Db _db;
    readonly SemaphoreSlim _one = new(1);

    public GameSizeService(Db db) => _db = db;

    /// <summary>A measurement younger than <see cref="FreshFor"/>, or null.</summary>
    public long? Cached(string folder)
    {
        var hit = _db.GameSizeGet(Key(folder));
        return hit is { } h && DateTime.UtcNow - h.MeasuredUtc < FreshFor ? h.Bytes : null;
    }

    /// <summary>Walks the folder and stores the total. Never throws; an unreadable folder counts what it could read.</summary>
    public async Task<long> MeasureAsync(string folder, CancellationToken ct = default)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var bytes = await Task.Run(() => Walk(folder, ct), ct).ConfigureAwait(false);
            try { _db.GameSizeSet(Key(folder), bytes, DateTime.UtcNow); }
            catch { /* the size still shows; it is just measured again next time */ }
            return bytes;
        }
        finally
        {
            _one.Release();
        }
    }

    /// <summary>
    /// The sum of every file under <paramref name="folder"/>. Junctions and
    /// symbolic links are not followed: a game that links to shared files
    /// elsewhere would otherwise count them as its own, or loop forever.
    /// </summary>
    public static long Walk(string folder, CancellationToken ct = default)
    {
        if (!Directory.Exists(folder)) return 0;
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
        long total = 0;
        try
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", options))
            {
                ct.ThrowIfCancellationRequested();
                try { total += file.Length; }
                catch { /* gone between listing and reading */ }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { /* a folder that vanished mid-walk: count what was found */ }
        return total;
    }

    static string Key(string folder)
    {
        try { return Path.GetFullPath(folder.Replace('/', '\\')).TrimEnd('\\').ToLowerInvariant(); }
        catch { return folder.ToLowerInvariant(); }
    }
}
