using System.Runtime.InteropServices;
using System.Text;

namespace Cogas.Services.Guides;

/// <summary>
/// Reads a picture from the Windows clipboard: a PNG if a program put one there, the
/// plain bitmap a screenshot leaves, or the first picture file that was copied.
/// Avalonia's own clipboard has no bitmap support on Windows, hence the direct calls.
/// </summary>
public static class ClipboardImage
{
    const uint CfUnicodeText = 13, CfDib = 8, CfHdrop = 15;
    static readonly string[] PictureExtensions = { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };

    public static bool IsPictureFile(string path) =>
        PictureExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>The picture's bytes in a format an image decoder reads, or null when the clipboard holds none.</summary>
    public static byte[]? TryRead()
    {
        if (!OperatingSystem.IsWindows()) return null;
        // Spreadsheet cells and the like are copied as text and as a picture of the text.
        // Whoever pastes those into a guide means the words.
        if (IsClipboardFormatAvailable(CfUnicodeText)) return null;
        var png = RegisterClipboardFormatW("PNG");
        if (!IsClipboardFormatAvailable(png) && !IsClipboardFormatAvailable(CfDib) && !IsClipboardFormatAvailable(CfHdrop))
            return null;
        if (!OpenClipboard(IntPtr.Zero)) return null;
        try
        {
            if (Bytes(png) is { } pngBytes) return pngBytes;
            if (Bytes(CfDib) is { } dib) return BmpFromDib(dib);

            var drop = GetClipboardData(CfHdrop);
            if (drop == IntPtr.Zero) return null;
            var count = DragQueryFileW(drop, 0xFFFFFFFF, null, 0);
            for (uint i = 0; i < count; i++)
            {
                var name = new StringBuilder(1024);
                if (DragQueryFileW(drop, i, name, (uint)name.Capacity) == 0) continue;
                var path = name.ToString();
                if (!IsPictureFile(path) || !File.Exists(path)) continue;
                try { return File.ReadAllBytes(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return null;
        }
        finally
        {
            CloseClipboard();
        }
    }

    static byte[]? Bytes(uint format)
    {
        var handle = GetClipboardData(format);
        if (handle == IntPtr.Zero) return null;
        var size = (long)GlobalSize(handle);
        if (size <= 0 || size > 256L * 1024 * 1024) return null;
        var pointer = GlobalLock(handle);
        if (pointer == IntPtr.Zero) return null;
        try
        {
            var bytes = new byte[size];
            Marshal.Copy(pointer, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    /// <summary>
    /// A clipboard bitmap is a .bmp file without its 14-byte file header. Putting the
    /// header back gives something any decoder reads.
    /// </summary>
    public static byte[]? BmpFromDib(byte[] dib)
    {
        if (dib.Length < 40) return null;
        var headerSize = BitConverter.ToInt32(dib, 0);
        if (headerSize < 40 || headerSize > dib.Length) return null;
        var bitCount = BitConverter.ToUInt16(dib, 14);
        var compression = BitConverter.ToInt32(dib, 16);
        var colorsUsed = BitConverter.ToUInt32(dib, 32);

        long extra = 0;
        if (bitCount <= 8) extra = (colorsUsed == 0 ? 1u << bitCount : colorsUsed) * 4L;
        else if (headerSize == 40 && compression == 3) extra = 12; // BI_BITFIELDS: three colour masks follow
        var offset = 14 + headerSize + extra;
        if (offset > 14L + dib.Length) return null;

        var bmp = new byte[14 + dib.Length];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BitConverter.GetBytes(bmp.Length).CopyTo(bmp, 2);
        BitConverter.GetBytes((int)offset).CopyTo(bmp, 10);
        dib.CopyTo(bmp, 14);
        return bmp;
    }

    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormatW(string name);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr handle);
    [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr handle);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern uint DragQueryFileW(IntPtr drop, uint index, StringBuilder? name, uint size);
}
