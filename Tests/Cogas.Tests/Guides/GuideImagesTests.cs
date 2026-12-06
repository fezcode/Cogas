using System.Security.Cryptography;
using Cogas.Models.Guides;
using Cogas.Services.Guides;
using SkiaSharp;
using Xunit;

namespace Cogas.Tests.Guides;

public class GuideImagesTests
{
    static readonly GuideProfile V1 = GuideProfile.V1;

    [Theory]
    [InlineData(2560, 1440, 1280, 720)]
    [InlineData(1920, 1080, 1280, 720)]
    [InlineData(1080, 1920, 405, 720)]
    [InlineData(640, 360, 640, 360)]
    [InlineData(1280, 720, 1280, 720)]
    [InlineData(4000, 1000, 1280, 320)]
    [InlineData(1, 5000, 1, 720)]
    [InlineData(100, 100, 100, 100)]
    public void PicturesAreScaledDownToFitAndNeverUp(int w, int h, int fitW, int fitH) =>
        Assert.Equal((fitW, fitH), GuideImages.Fit(w, h, V1));

    /// <summary>A picture with enough detail that it does not compress to nothing.</summary>
    static byte[] Picture(int w, int h, SKEncodedImageFormat format = SKEncodedImageFormat.Png, bool alpha = false, bool noise = false)
    {
        using var bmp = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(alpha ? SKColors.Transparent : SKColors.DarkSlateBlue);
            using var paint = new SKPaint { Color = SKColors.Orange, IsAntialias = true };
            canvas.DrawCircle(w / 2f, h / 2f, Math.Min(w, h) / 3f, paint);
        }
        if (noise)
        {
            var random = new Random(7);
            for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                bmp.SetPixel(x, y, new SKColor((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256)));
        }
        using var image = SKImage.FromBitmap(bmp);
        using var data = image.Encode(format, 95);
        return data.ToArray();
    }

    [Fact]
    public void ALargeScreenshotBecomesA720pWebp()
    {
        var result = GuideImages.Process(Picture(2560, 1440), V1, GuideImageFormat.Webp);
        Assert.Equal("image/webp", result.Mime);
        Assert.Equal(".webp", result.Extension);
        Assert.Equal((1280, 720), (result.Width, result.Height));
        Assert.True(result.Bytes.Length <= V1.MaxFileBytes);
        Assert.True(GuideImages.IsCleanWebp(result.Bytes));

        using var decoded = SKBitmap.Decode(result.Bytes);
        Assert.Equal((1280, 720), (decoded.Width, decoded.Height));
    }

    [Fact]
    public void TheFileNameIsTheStartOfTheContentHash()
    {
        var result = GuideImages.Process(Picture(800, 600), V1, GuideImageFormat.Webp);
        var hash = Convert.ToHexString(SHA256.HashData(result.Bytes)).ToLowerInvariant();
        Assert.Equal(hash, result.Sha256);
        Assert.Equal(64, result.Sha256.Length);
        Assert.Equal(hash[..12] + ".webp", result.FileName);
    }

    [Fact]
    public void JpegIsAvailableAndCarriesOnlyAllowedSegments()
    {
        var result = GuideImages.Process(Picture(1920, 1080), V1, GuideImageFormat.Jpeg);
        Assert.Equal("image/jpeg", result.Mime);
        Assert.Equal(".jpg", result.Extension);
        Assert.Equal((1280, 720), (result.Width, result.Height));
        Assert.True(GuideImages.IsCleanJpeg(result.Bytes));
    }

    [Fact]
    public void ASmallPictureKeepsItsSize()
    {
        var result = GuideImages.Process(Picture(320, 200), V1, GuideImageFormat.Webp);
        Assert.Equal((320, 200), (result.Width, result.Height));
    }

    [Fact]
    public void TransparencySurvivesInWebpAndBecomesWhiteInJpeg()
    {
        var webp = GuideImages.Process(Picture(400, 300, alpha: true), V1, GuideImageFormat.Webp);
        Assert.True(GuideImages.IsCleanWebp(webp.Bytes));
        using (var decoded = SKBitmap.Decode(webp.Bytes))
            Assert.Equal(0, decoded.GetPixel(2, 2).Alpha);

        var jpeg = GuideImages.Process(Picture(400, 300, alpha: true), V1, GuideImageFormat.Jpeg);
        Assert.True(GuideImages.IsCleanJpeg(jpeg.Bytes));
        using (var decoded = SKBitmap.Decode(jpeg.Bytes))
        {
            var corner = decoded.GetPixel(2, 2);
            Assert.True(corner.Red > 240 && corner.Green > 240 && corner.Blue > 240);
        }
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Webp)]
    [InlineData(SKEncodedImageFormat.Png)]
    public void EveryAcceptedInputTypeDecodes(SKEncodedImageFormat format) =>
        Assert.Equal((500, 400), (GuideImages.Process(Picture(500, 400, format), V1, GuideImageFormat.Webp).Width,
            GuideImages.Process(Picture(500, 400, format), V1, GuideImageFormat.Webp).Height));

    [Fact]
    public void SomethingThatIsNotAPictureIsRefusedWithAReason()
    {
        var ex = Assert.Throws<ImageRefusedException>(() =>
            GuideImages.Process(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, V1, GuideImageFormat.Webp));
        Assert.Contains("not a picture", ex.Message);
        Assert.Throws<ImageRefusedException>(() => GuideImages.Process(Array.Empty<byte>(), V1, GuideImageFormat.Webp));
    }

    [Fact]
    public void QualityStepsDownUntilThePictureFits()
    {
        var noisy = Picture(640, 360, noise: true);
        var full = GuideImages.Process(noisy, V1, GuideImageFormat.Jpeg);
        var tight = V1 with { MaxFileBytes = full.Bytes.Length * 7 / 10 };

        var squeezed = GuideImages.Process(noisy, tight, GuideImageFormat.Jpeg);
        Assert.True(squeezed.Bytes.Length <= tight.MaxFileBytes);
        Assert.Equal((640, 360), (squeezed.Width, squeezed.Height));
    }

    [Fact]
    public void APictureThatCannotFitIsRefused()
    {
        var ex = Assert.Throws<ImageRefusedException>(() =>
            GuideImages.Process(Picture(640, 360, noise: true), V1 with { MaxFileBytes = 500 }, GuideImageFormat.Jpeg));
        Assert.Contains("lowest quality", ex.Message);
    }

    static byte[] WithExif(byte[] jpeg)
    {
        var exif = new byte[] { 0xFF, 0xE1, 0x00, 0x08, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0 };
        return jpeg.Take(2).Concat(exif).Concat(jpeg.Skip(2)).ToArray();
    }

    [Fact]
    public void AJpegWithExifOrTrailingBytesIsNotClean()
    {
        var clean = GuideImages.Process(Picture(300, 200), V1, GuideImageFormat.Jpeg).Bytes;
        Assert.True(GuideImages.IsCleanJpeg(clean));
        Assert.False(GuideImages.IsCleanJpeg(WithExif(clean)));
        Assert.False(GuideImages.IsCleanJpeg(clean.Concat(new byte[] { 0 }).ToArray()));
        Assert.False(GuideImages.IsCleanJpeg(clean.Take(clean.Length - 2).ToArray()));
        Assert.False(GuideImages.IsCleanJpeg(new byte[] { 1, 2, 3 }));
    }

    [Fact]
    public void AWebpWithAnExifChunkOrTrailingBytesIsNotClean()
    {
        var clean = GuideImages.Process(Picture(300, 200), V1, GuideImageFormat.Webp).Bytes;
        Assert.True(GuideImages.IsCleanWebp(clean));

        var chunk = new byte[] { (byte)'E', (byte)'X', (byte)'I', (byte)'F', 2, 0, 0, 0, 1, 2 };
        var dirty = clean.Concat(chunk).ToArray();
        BitConverter.GetBytes((uint)(dirty.Length - 8)).CopyTo(dirty, 4);
        Assert.False(GuideImages.IsCleanWebp(dirty));
        Assert.False(GuideImages.IsCleanWebp(clean.Concat(new byte[] { 0, 0 }).ToArray()));
    }

    [Fact]
    public void MetadataInTheSourceDoesNotReachTheOutput()
    {
        var withExif = WithExif(Picture(600, 400, SKEncodedImageFormat.Jpeg));
        Assert.True(GuideImages.IsCleanJpeg(GuideImages.Process(withExif, V1, GuideImageFormat.Jpeg).Bytes));
        Assert.True(GuideImages.IsCleanWebp(GuideImages.Process(withExif, V1, GuideImageFormat.Webp).Bytes));
    }

    [Fact]
    public void AClipboardBitmapBecomesAFileADecoderReads()
    {
        // A 2x1 24-bit bitmap as the clipboard holds it: the 40-byte header, then one padded row.
        var dib = new byte[40 + 8];
        BitConverter.GetBytes(40).CopyTo(dib, 0);
        BitConverter.GetBytes(2).CopyTo(dib, 4);
        BitConverter.GetBytes(1).CopyTo(dib, 8);
        BitConverter.GetBytes((ushort)1).CopyTo(dib, 12);
        BitConverter.GetBytes((ushort)24).CopyTo(dib, 14);
        dib[40] = 255; // first pixel blue
        dib[45] = 255; // second pixel red

        var bmp = ClipboardImage.BmpFromDib(dib)!;
        using var decoded = SKBitmap.Decode(bmp);

        Assert.Equal(2, decoded.Width);
        Assert.Equal(1, decoded.Height);
        Assert.Equal(255, decoded.GetPixel(0, 0).Blue);
        Assert.Equal(255, decoded.GetPixel(1, 0).Red);
    }

    [Fact]
    public void AClipboardBitmapCutShortIsRefused() =>
        Assert.Null(ClipboardImage.BmpFromDib(new byte[12]));
}
