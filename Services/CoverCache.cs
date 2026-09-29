using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;
using Cogas.Models;

namespace Cogas.Services;

/// <summary>
/// Hands out decoded cover bitmaps, memoized per reference for the app's lifetime.
/// Store URLs are downloaded once to disk; user-chosen covers come out of the
/// database (see <see cref="CoverRef"/>); bare local paths load directly.
/// </summary>
public sealed class CoverCache
{
    readonly string _dir;
    readonly Func<long, byte[]?>? _storedImages;
    readonly ConcurrentDictionary<string, Task<Bitmap?>> _memo = new();

    /// <param name="dir">Where downloaded store art is kept.</param>
    /// <param name="storedImages">Resolves a <see cref="CoverRef"/> id to the image bytes
    /// the database holds; without it such references simply draw nothing.</param>
    public CoverCache(string dir, Func<long, byte[]?>? storedImages = null)
    {
        _dir = dir;
        _storedImages = storedImages;
        Directory.CreateDirectory(dir);
    }

    /// <summary>Tile-sized art: every grid and list asks for the same width.</summary>
    public const int TileWidth = 300;

    public Task<Bitmap?> GetAsync(string? url)
    {
        if (string.IsNullOrEmpty(url)) return Task.FromResult<Bitmap?>(null);
        return _memo.GetOrAdd(url, u => LoadAsync(u, TileWidth));
    }

    /// <summary>
    /// The image decoded to <paramref name="width"/> pixels across — a full-screen
    /// backdrop, or a tiny one meant to come out blurred. Not memoized: bitmaps that
    /// size would pile up for the life of the app, so the caller keeps what it needs.
    /// The download underneath is still shared with every other size.
    /// </summary>
    public Task<Bitmap?> DecodeAsync(string? url, int width)
    {
        if (string.IsNullOrEmpty(url) || width <= 0) return Task.FromResult<Bitmap?>(null);
        return LoadAsync(url, width);
    }

    async Task<Bitmap?> LoadAsync(string url, int width)
    {
        try
        {
            if (CoverRef.TryParse(url, out var imageId))
                return await Task.Run(() => LoadStored(imageId, width)).ConfigureAwait(false);

            string path;
            if (!url.Contains("://"))
            {
                path = url; // local file
            }
            else
            {
                path = Path.Combine(_dir, Hash(url) + ".img");
                if (!File.Exists(path))
                {
                    using var resp = await Http.Client.GetAsync(url).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode) return null;
                    var bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes.Length < 128) return null; // error stub, not an image
                    await File.WriteAllBytesAsync(path, bytes).ConfigureAwait(false);
                }
            }
            if (!File.Exists(path)) return null;
            // Decoding a large backdrop is not free; keep it off the UI thread.
            return await Task.Run(() =>
            {
                using var fs = File.OpenRead(path);
                return Bitmap.DecodeToWidth(fs, width);
            }).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    Bitmap? LoadStored(long imageId, int width)
    {
        var bytes = _storedImages?.Invoke(imageId);
        if (bytes == null || bytes.Length == 0) return null;
        using var ms = new MemoryStream(bytes, writable: false);
        return Bitmap.DecodeToWidth(ms, width);
    }

    static string Hash(string s) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s)))[..24];
}
