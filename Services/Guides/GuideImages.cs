using System.Security.Cryptography;
using System.Text;
using Cogas.Models.Guides;
using SkiaSharp;

namespace Cogas.Services.Guides;

public enum GuideImageFormat
{
    Webp,
    Jpeg,
}

/// <summary>The picture cannot go into a guide; the message says why, in words for the user.</summary>
public sealed class ImageRefusedException : Exception
{
    public ImageRefusedException(string message) : base(message) { }
}

/// <summary>
/// Turns whatever was pasted or dropped into a picture the profile accepts: scaled
/// down to fit, never up, and always re-encoded so nothing of the source's metadata
/// (camera, place, software) survives.
/// </summary>
public static class GuideImages
{
    static readonly int[] Qualities = { 85, 75, 65, 55, 45, 35 };

    /// <summary>The size to store: the same picture inside the profile's box, aspect kept.</summary>
    public static (int Width, int Height) Fit(int width, int height, GuideProfile profile)
    {
        if (width <= 0 || height <= 0) return (0, 0);
        var scale = Math.Min(1.0, Math.Min((double)profile.MaxWidth / width, (double)profile.MaxHeight / height));
        return (Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)));
    }

    public static ProcessedImage Process(byte[] input, GuideProfile profile, GuideImageFormat format)
    {
        using var source = Decode(input);
        var (w, h) = Fit(source.Width, source.Height, profile);

        using var surface = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888,
            format == GuideImageFormat.Jpeg ? SKAlphaType.Opaque : SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
        using (var canvas = new SKCanvas(surface))
        {
            // JPEG has no transparency; put the picture on white rather than on black.
            canvas.Clear(format == GuideImageFormat.Jpeg ? SKColors.White : SKColors.Transparent);
            using var paint = new SKPaint { FilterQuality = SKFilterQuality.High, IsAntialias = true };
            canvas.DrawBitmap(source, new SKRect(0, 0, w, h), paint);
        }

        using var image = SKImage.FromBitmap(surface);
        foreach (var quality in Qualities)
        {
            using var data = image.Encode(
                format == GuideImageFormat.Jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Webp, quality);
            if (data == null) break;
            if (data.Size > profile.MaxFileBytes) continue;

            var bytes = data.ToArray();
            // What goes into a guide is checked the way the site will check it, not assumed.
            if (!(format == GuideImageFormat.Jpeg ? IsCleanJpeg(bytes) : IsCleanWebp(bytes)))
                throw new ImageRefusedException("This picture could not be saved without extra data in it, so it was not added.");
            return new ProcessedImage(bytes,
                format == GuideImageFormat.Jpeg ? "image/jpeg" : "image/webp",
                format == GuideImageFormat.Jpeg ? ".jpg" : ".webp",
                w, h, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
        }

        throw new ImageRefusedException(
            $"This picture is still over {profile.MaxFileBytes / 1024} KB at the lowest quality, so it was not added.");
    }

    /// <summary>The first frame, upright: a photo's rotation lives in metadata that is about to be dropped.</summary>
    /// <summary>
    /// Whether a picture file in a vault is safe to put on screen: it opens as a picture
    /// and is no bigger than a hand-placed one could reasonably be. Cogas's own are 1280 x 720
    /// at most; a file far beyond that is not decoded at all.
    /// </summary>
    public static bool Showable(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length == 0 || file.Length > 16 * 1024 * 1024) return false;
            using var codec = SKCodec.Create(path);
            return codec != null && codec.Info.Width is > 0 and <= 4096 && codec.Info.Height is > 0 and <= 4096;
        }
        catch (Exception)
        {
            return false;
        }
    }

    static SKBitmap Decode(byte[] input)
    {
        if (input.Length == 0) throw new ImageRefusedException("There is no picture there.");
        SKBitmap? bitmap = null;
        var origin = SKEncodedOrigin.TopLeft;
        try
        {
            using var stream = new SKMemoryStream(input);
            using var codec = SKCodec.Create(stream);
            if (codec != null)
            {
                origin = codec.EncodedOrigin;
                var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
                if (info.Width > 0 && info.Height > 0 && (long)info.Width * info.Height <= 100_000_000)
                {
                    bitmap = new SKBitmap(info);
                    var result = codec.GetPixels(info, bitmap.GetPixels());
                    if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
                    {
                        bitmap.Dispose();
                        bitmap = null;
                    }
                }
            }
        }
        catch
        {
            bitmap?.Dispose();
            bitmap = null;
        }

        if (bitmap == null)
            throw new ImageRefusedException("That is not a picture Cogas can read. PNG, JPEG, WebP, BMP and GIF work.");
        return Upright(bitmap, origin);
    }

    static SKBitmap Upright(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        var degrees = origin switch
        {
            SKEncodedOrigin.RightTop => 90,
            SKEncodedOrigin.BottomRight => 180,
            SKEncodedOrigin.LeftBottom => 270,
            _ => 0,
        };
        if (degrees == 0) return bitmap;

        var swap = degrees != 180;
        var turned = new SKBitmap(new SKImageInfo(swap ? bitmap.Height : bitmap.Width, swap ? bitmap.Width : bitmap.Height,
            SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(turned))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Translate(turned.Width / 2f, turned.Height / 2f);
            canvas.RotateDegrees(degrees);
            canvas.Translate(-bitmap.Width / 2f, -bitmap.Height / 2f);
            canvas.DrawBitmap(bitmap, 0, 0);
        }
        bitmap.Dispose();
        return turned;
    }

    // ---- the site's metadata allowlist (format section 4) ----

    /// <summary>
    /// True when a JPEG holds only what the site accepts: JFIF/JFXX, an ICC profile, the
    /// Adobe marker, an empty comment and the coding segments, with nothing after the end.
    /// </summary>
    public static bool IsCleanJpeg(ReadOnlySpan<byte> b)
    {
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8) return false;
        var i = 2;
        while (true)
        {
            if (i + 1 >= b.Length || b[i] != 0xFF) return false;
            while (i + 1 < b.Length && b[i + 1] == 0xFF) i++; // fill bytes
            if (i + 1 >= b.Length) return false;
            var marker = b[i + 1];
            i += 2;

            if (marker == 0xD9) return i == b.Length;
            if (marker is >= 0xD0 and <= 0xD7) continue;

            if (i + 1 >= b.Length) return false;
            var length = (b[i] << 8) | b[i + 1];
            if (length < 2 || i + length > b.Length) return false;
            var payload = b.Slice(i + 2, length - 2);

            var allowed = marker switch
            {
                0xE0 => StartsWith(payload, "JFIF") || StartsWith(payload, "JFXX"),
                0xE2 => StartsWith(payload, "ICC_PROFILE"),
                0xEE => StartsWith(payload, "Adobe"),
                0xFE => payload.Length == 0,
                0xC4 or 0xDB or 0xDD or 0xDA => true,
                >= 0xC0 and <= 0xCF => marker != 0xC8 && marker != 0xCC,
                _ => false,
            };
            if (!allowed) return false;
            i += length;

            if (marker != 0xDA) continue;
            // Entropy-coded data runs until the next real marker.
            while (i + 1 < b.Length)
            {
                if (b[i] == 0xFF && b[i + 1] != 0x00 && b[i + 1] != 0xFF && !(b[i + 1] is >= 0xD0 and <= 0xD7)) break;
                i++;
            }
        }
    }

    /// <summary>True when a WebP holds only picture data and a colour profile, with nothing after it.</summary>
    public static bool IsCleanWebp(ReadOnlySpan<byte> b)
    {
        if (b.Length < 12 || !StartsWith(b, "RIFF") || !StartsWith(b.Slice(8), "WEBP")) return false;
        var riff = BitConverter.ToUInt32(b.Slice(4, 4));
        if (riff + 8 != (uint)b.Length) return false;

        var i = 12;
        var any = false;
        while (i < b.Length)
        {
            if (i + 8 > b.Length) return false;
            var name = Encoding.ASCII.GetString(b.Slice(i, 4));
            var size = BitConverter.ToUInt32(b.Slice(i + 4, 4));
            if (name is not ("VP8 " or "VP8L" or "VP8X" or "ALPH" or "ICCP")) return false;
            var next = (long)i + 8 + size + (size & 1);
            if (next > b.Length) return false;
            i = (int)next;
            any = true;
        }
        return any;
    }

    static bool StartsWith(ReadOnlySpan<byte> bytes, string ascii)
    {
        if (bytes.Length < ascii.Length) return false;
        for (var i = 0; i < ascii.Length; i++)
            if (bytes[i] != ascii[i]) return false;
        return true;
    }
}
