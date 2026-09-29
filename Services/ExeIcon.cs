using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Cogas.Services;

/// <summary>A game's own icon, large, and the colour it is mostly made of.</summary>
public sealed record GameIcon(Bitmap Image, Color Tint)
{
    /// <summary>What the icon sits on in place of a cover: its own colour, deepening downwards. UI thread only.</summary>
    public IBrush Ground()
    {
        static Color Shade(Color c, double f) =>
            Color.FromRgb((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));
        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0.6, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Shade(Tint, 0.62), 0),
                new GradientStop(Shade(Tint, 0.2), 1),
            },
        };
    }
}

/// <summary>An icon as raw premultiplied BGRA, top row first.</summary>
public sealed record IconPixels(byte[] Bgra, int Width, int Height);

/// <summary>
/// The icon a Windows executable carries, at up to 256 pixels, through the shell —
/// the same image Explorer shows at its largest view. For games no store has art
/// for (Battle.net, EA, a hand-added exe) it is the one picture that is truly
/// theirs, which is what the Hisashi widget falls back to as well.
///
/// <see cref="System.Drawing.Icon.ExtractAssociatedIcon"/> would only give 32
/// pixels; asking the shell's image factory gets the jumbo size when the exe has it.
/// </summary>
public static class ExeIcon
{
    public const int Size = 256;

    /// <summary>The icon and its tint, or null when there is no such file or it has no icon. Never throws.</summary>
    public static GameIcon? Load(string exePath)
    {
        if (ReadPixels(exePath) is not { } icon) return null;
        try
        {
            var handle = GCHandle.Alloc(icon.Bgra, GCHandleType.Pinned);
            try
            {
                // The shell hands back premultiplied BGRA, which is what Avalonia draws natively.
                var bitmap = new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, handle.AddrOfPinnedObject(),
                    new PixelSize(icon.Width, icon.Height), new Vector(96, 96), icon.Width * 4);
                return new GameIcon(bitmap, Tint(icon.Bgra));
            }
            finally
            {
                handle.Free();
            }
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// The icon's pixels, read on the one thread kept for it. The shell's image
    /// factory is an apartment-threaded COM object: called from pool threads,
    /// several at once — which is how a row of tiles asks — it fails some of the
    /// time, and a failed icon stays missing for the session. One STA thread,
    /// one icon at a time, does not.
    /// </summary>
    public static IconPixels? ReadPixels(string exePath)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
        var done = new TaskCompletionSource<IconPixels?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Queue.Add(() =>
        {
            try { done.SetResult(ReadPixelsHere(exePath)); }
            catch { done.SetResult(null); }
        });
        return done.Task.Wait(TimeSpan.FromSeconds(10)) ? done.Task.Result : null;
    }

    static readonly System.Collections.Concurrent.BlockingCollection<Action> Queue = StartWorker();

    static System.Collections.Concurrent.BlockingCollection<Action> StartWorker()
    {
        var queue = new System.Collections.Concurrent.BlockingCollection<Action>();
        var thread = new Thread(() =>
        {
            foreach (var work in queue.GetConsumingEnumerable()) work();
        })
        { IsBackground = true, Name = "Cogas exe icons" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return queue;
    }

    /// <summary>Reads the icon on the calling thread. Use <see cref="ReadPixels"/>; this is its body.</summary>
    public static IconPixels? ReadPixelsHere(string exePath)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return null;
        IntPtr hbmp = IntPtr.Zero;
        try
        {
            // The shell will not parse forward slashes, and Ubisoft records its
            // install folders with them ("D:/Games/Ubisoft/...").
            exePath = Path.GetFullPath(exePath);
            var iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(exePath, IntPtr.Zero, ref iid, out var factory) != 0 || factory == null)
                return null;
            try
            {
                if (factory.GetImage(new NativeSize { cx = Size, cy = Size },
                        SiigbfIconOnly | SiigbfBiggerSizeOk, out hbmp) != 0 || hbmp == IntPtr.Zero)
                    return null;
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
            return FromHBitmap(hbmp);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (hbmp != IntPtr.Zero) DeleteObject(hbmp);
        }
    }

    static IconPixels? FromHBitmap(IntPtr hbmp)
    {
        var info = new BITMAP();
        if (GetObject(hbmp, Marshal.SizeOf<BITMAP>(), ref info) == 0 || info.bmWidth <= 0 || info.bmHeight <= 0)
            return null;
        int w = info.bmWidth, h = info.bmHeight, stride = w * 4;

        var header = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
            biWidth = w,
            biHeight = -h, // top-down
            biPlanes = 1,
            biBitCount = 32,
        };
        var pixels = new byte[stride * h];
        var dc = GetDC(IntPtr.Zero);
        try
        {
            if (GetDIBits(dc, hbmp, 0, (uint)h, pixels, ref header, 0) == 0) return null;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, dc);
        }

        // An icon with no alpha channel comes back fully transparent; treat it as opaque.
        bool anyAlpha = false;
        for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) { anyAlpha = true; break; }
        if (!anyAlpha) for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;

        return new IconPixels(pixels, w, h);
    }

    /// <summary>
    /// The icon's colour: the average of its opaque pixels, weighted towards the
    /// saturated ones, so a red emblem on a grey frame reads as red rather than
    /// a muddy mix of the two.
    /// </summary>
    public static Color Tint(byte[] bgra)
    {
        double r = 0, g = 0, b = 0, weight = 0;
        for (int i = 0; i + 3 < bgra.Length; i += 4)
        {
            int a = bgra[i + 3];
            if (a < 200) continue;
            // Undo the premultiplication to get the real colour.
            double pb = bgra[i] * 255.0 / a, pg = bgra[i + 1] * 255.0 / a, pr = bgra[i + 2] * 255.0 / a;
            double max = Math.Max(pr, Math.Max(pg, pb)), min = Math.Min(pr, Math.Min(pg, pb));
            double w = 0.15 + (max - min) / 255.0;
            r += pr * w; g += pg * w; b += pb * w; weight += w;
        }
        if (weight <= 0) return Color.FromRgb(0x2A, 0x33, 0x45);
        return Color.FromRgb((byte)Math.Clamp(r / weight, 0, 255), (byte)Math.Clamp(g / weight, 0, 255),
            (byte)Math.Clamp(b / weight, 0, 255));
    }

    // ---- interop ----

    const int SiigbfBiggerSizeOk = 0x1, SiigbfIconOnly = 0x4;

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(NativeSize size, int flags, out IntPtr phbm);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeSize { public int cx, cy; }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAP
    {
        public int bmType, bmWidth, bmHeight, bmWidthBytes;
        public ushort bmPlanes, bmBitsPixel;
        public IntPtr bmBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);

    [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int size, ref BITMAP bmp);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")]
    static extern int GetDIBits(IntPtr dc, IntPtr bmp, uint start, uint lines, byte[] bits, ref BITMAPINFOHEADER info, uint usage);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
}
