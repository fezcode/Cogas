using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;

namespace Cogas.Services;

/// <summary>
/// Downloads cover art once to disk and hands out decoded bitmaps, memoized per URL
/// for the app's lifetime. Local file paths (custom-game covers) load directly.
/// </summary>
public sealed class CoverCache
{
    readonly string _dir;
    readonly ConcurrentDictionary<string, Task<Bitmap?>> _memo = new();

    public CoverCache(string dir)
    {
        _dir = dir;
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

    static string Hash(string s) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s)))[..24];
}
