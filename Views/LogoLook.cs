using Avalonia;
using Avalonia.Media.Imaging;

namespace Cogas.Views;

/// <summary>What a decoded logo looks like: whether there is anything in it, and whether it is dark.</summary>
internal readonly record struct LogoLook(Bitmap Image, bool Blank, bool Dark)
{
    /// <summary>
    /// Under half a percent of solid pixels is a placeholder, not a logo; solid
    /// pixels averaging under a fifth of full brightness are a dark wordmark.
    /// </summary>
    public static LogoLook Of(Bitmap bitmap)
    {
        try
        {
            var size = bitmap.PixelSize;
            int stride = size.Width * 4, bytes = stride * size.Height;
            var buffer = System.Runtime.InteropServices.Marshal.AllocHGlobal(bytes);
            try
            {
                bitmap.CopyPixels(new PixelRect(size), buffer, bytes, stride);
                var px = new byte[bytes];
                System.Runtime.InteropServices.Marshal.Copy(buffer, px, 0, bytes);
                long solid = 0;
                double light = 0;
                for (int i = 0; i + 3 < px.Length; i += 4)
                {
                    int a = px[i + 3];
                    if (a < 128) continue;
                    solid++;
                    // Premultiplied or not, at this alpha the channels are close to true.
                    light += (px[i] * 0.2 + px[i + 1] * 0.6 + px[i + 2] * 0.2) * 255.0 / a;
                }
                long total = (long)size.Width * size.Height;
                bool blank = total == 0 || solid < total * 0.005;
                bool dark = !blank && light / solid < 255 * 0.2;
                return new LogoLook(bitmap, blank, dark);
            }
            finally
            {
                System.Runtime.InteropServices.Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            // Unreadable pixels: draw it as it is rather than lose it.
            return new LogoLook(bitmap, false, false);
        }
    }
}
