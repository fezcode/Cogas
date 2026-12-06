# Captures the Cogas main window in every theme and on every page, and optionally
# compares the result against an earlier capture.
#
# This exists to prove that a change to the shell moved nothing. It drives the real
# app through its developer flags (--theme, --page), so it shows the user's own
# library; pages fed from the web (Store, Deals) differ a little from run to run,
# which is why the comparison reports where a difference is and not only how big.
# It moves the mouse pointer to the top-left corner of the screen while it runs.
#
#   tools\shell-shots.ps1 -Out C:\shots\before
#   tools\shell-shots.ps1 -Out C:\shots\after -Compare C:\shots\before
#   tools\shell-shots.ps1 -Out C:\shots\after -Compare C:\shots\before -Quick
#
# -OnlyThemes and -OnlyPages replace the built-in lists, for a look at one combination.
#
# -Quick captures every theme on Library, and every page in one light and one dark
# theme: the combinations that exercise each token and each view once.
param(
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Compare,
    [string]$Exe,
    [int]$WaitSeconds = 12,
    [double]$MaxPercent = 0.5,
    [string[]]$OnlyThemes,
    [string[]]$OnlyPages,
    [switch]$Quick,
    [switch]$CompareOnly
)

$ErrorActionPreference = 'Stop'
if (-not $Exe) {
    $here = Split-Path -Parent $MyInvocation.MyCommand.Path
    $Exe = Join-Path $here (Join-Path '..' (Join-Path 'bin' (Join-Path 'Debug' (Join-Path 'net8.0' 'Cogas.exe'))))
}

Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class ShellShots
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    // Called once before any capture. Whether this process is DPI aware changes
    // the size GetWindowRect reports, and the switch only takes hold after the
    // first window call, so the first screenshot of a run used to come out at a
    // different size from the rest.
    public static void Warm()
    {
        SetProcessDPIAware();
        RECT r;
        GetWindowRect(GetDesktopWindow(), out r);
    }

    [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);

    // A pointer resting over the window lights up whatever is under it, and that
    // hover highlight then shows as a difference. Parked in the corner, it cannot.
    public static void ParkPointer() { SetCursorPos(0, 0); }

    public static void Capture(IntPtr hwnd, string path)
    {
        RECT r;
        if (!GetWindowRect(hwnd, out r)) throw new InvalidOperationException("GetWindowRect failed");
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (w <= 0 || h <= 0) throw new InvalidOperationException("window has no size");
        using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
        {
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                try { PrintWindow(hwnd, hdc, 2); }   // PW_RENDERFULLCONTENT
                finally { g.ReleaseHdc(hdc); }
            }
            bmp.Save(path, ImageFormat.Png);
        }
    }

    // Percentage of pixels whose channels differ by more than the tolerance, and
    // the box that holds them. A size mismatch counts as wholly different.
    public static string Diff(string a, string b, int tolerance, out double percent)
    {
        using (var x = new Bitmap(a))
        using (var y = new Bitmap(b))
        {
            if (x.Width != y.Width || x.Height != y.Height)
            {
                percent = 100;
                return "size " + x.Width + "x" + x.Height + " vs " + y.Width + "x" + y.Height;
            }
            var rect = new Rectangle(0, 0, x.Width, x.Height);
            var dx = x.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dy = y.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int n = dx.Stride * x.Height;
            var bx = new byte[n]; var by = new byte[n];
            Marshal.Copy(dx.Scan0, bx, 0, n);
            Marshal.Copy(dy.Scan0, by, 0, n);
            x.UnlockBits(dx); y.UnlockBits(dy);

            long differing = 0;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int row = 0; row < x.Height; row++)
            {
                int o = row * dx.Stride;
                for (int col = 0; col < x.Width; col++, o += 4)
                {
                    if (Math.Abs(bx[o] - by[o]) > tolerance ||
                        Math.Abs(bx[o + 1] - by[o + 1]) > tolerance ||
                        Math.Abs(bx[o + 2] - by[o + 2]) > tolerance)
                    {
                        differing++;
                        if (col < minX) minX = col; if (col > maxX) maxX = col;
                        if (row < minY) minY = row; if (row > maxY) maxY = row;
                    }
                }
            }
            percent = 100.0 * differing / ((long)x.Width * x.Height);
            return differing == 0 ? "identical"
                : "box " + minX + "," + minY + " to " + maxX + "," + maxY;
        }
    }
}
'@

$themes = 'default', 'tuscan-vine', 'sunlit-forest', 'midnight-teal', 'deep-harbor',
          'orchid-dusk', 'blueprint', 'harbor-night', 'lantern-oak'
$pages = 'library', 'store', 'deals', 'wishlist', 'storage', 'settings'

# Under -File a list arrives as one comma-joined string.
if ($OnlyThemes) { $themes = @($OnlyThemes -split ',') }
if ($OnlyPages) { $pages = @($OnlyPages -split ',') }

$shots = New-Object System.Collections.Generic.List[object]
foreach ($t in $themes) {
    foreach ($p in $pages) {
        if ($Quick -and $p -ne 'library' -and $t -ne 'default' -and $t -ne 'harbor-night') { continue }
        $shots.Add([pscustomobject]@{ Theme = $t; Page = $p; File = "$t-$p.png" })
    }
}

New-Item -ItemType Directory -Force $Out | Out-Null
[ShellShots]::Warm()

if (-not $CompareOnly) {
    $Exe = (Resolve-Path $Exe).Path
    foreach ($s in $shots) {
        $proc = Start-Process -FilePath $Exe -ArgumentList '--theme', $s.Theme, '--page', $s.Page -PassThru
        try {
            $deadline = (Get-Date).AddSeconds(40)
            while ($proc.MainWindowHandle -eq [IntPtr]::Zero) {
                if ((Get-Date) -gt $deadline) { throw "no window for $($s.File)" }
                Start-Sleep -Milliseconds 300
                $proc.Refresh()
            }
            [ShellShots]::ParkPointer()
            Start-Sleep -Seconds $WaitSeconds
            $proc.Refresh()
            [ShellShots]::Capture($proc.MainWindowHandle, (Join-Path $Out $s.File))
            Write-Host "captured $($s.File)"
        }
        finally {
            if (-not $proc.HasExited) { $proc.Kill(); $proc.WaitForExit(5000) | Out-Null }
        }
    }
}

if (-not $Compare) { exit 0 }

$over = 0
foreach ($s in $shots) {
    $a = Join-Path $Compare $s.File
    $b = Join-Path $Out $s.File
    if (-not (Test-Path $a) -or -not (Test-Path $b)) { Write-Host "MISSING  $($s.File)"; $over++; continue }
    $percent = 0.0
    $where = [ShellShots]::Diff($a, $b, 8, [ref]$percent)
    $flag = if ($percent -gt $MaxPercent) { $over++; 'OVER ' } else { 'ok   ' }
    Write-Host ("{0} {1,7:N3}%  {2,-28} {3}" -f $flag, $percent, $s.File, $where)
}
if ($over -gt 0) { Write-Host "$over file(s) over $MaxPercent%"; exit 1 }
Write-Host 'all within tolerance'
exit 0
