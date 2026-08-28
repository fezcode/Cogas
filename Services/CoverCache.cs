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

    public Task<Bitmap?> GetAsync(string? url)
    {
        if (string.IsNullOrEmpty(url)) return Task.FromResult<Bitmap?>(null);
        return _memo.GetOrAdd(url, LoadAsync);
    }

    async Task<Bitmap?> LoadAsync(string url)
    {
        try
        {
            if (CoverRef.TryParse(url, out var imageId))
                return await Task.Run(() => LoadStored(imageId)).ConfigureAwait(false);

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
            using var fs = File.OpenRead(path);
            return Bitmap.DecodeToWidth(fs, 300);
        }
        catch
        {
            return null;
        }
    }

    Bitmap? LoadStored(long imageId)
    {
        var bytes = _storedImages?.Invoke(imageId);
        if (bytes == null || bytes.Length == 0) return null;
        using var ms = new MemoryStream(bytes, writable: false);
        return Bitmap.DecodeToWidth(ms, 300);
    }

    static string Hash(string s) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s)))[..24];
}
