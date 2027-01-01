using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;
using DesktopSpark.Interop;

namespace DesktopSpark.App;

/// <summary>
/// One transparent, topmost, click-through overlay per monitor: draws the rounded border band
/// along the four screen edges.
/// </summary>
public sealed class OverlayWindow : Window
{
    private const int WM_DPICHANGED = 0x02E0;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int WM_NCHITTEST = 0x0084;

    private readonly FrameSettings _settings;
    private readonly WinRect _bounds;
    private readonly IntPtr _monitor;

    public OverlayWindow(FrameSettings settings, MonitorDescriptor monitor)
    {
        _settings = settings;
        _monitor = monitor.Handle;
        _bounds = monitor.Bounds;
        Monitor = monitor;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        Background = System.Windows.Media.Brushes.Transparent;
        IsHitTestVisible = settings.ClickThrough;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;

        SourceInitialized += (_, _) => InitializeOverlay();
        Loaded += (_, _) =>
        {
            if (Content is SparkFrame frame)
            {
                UpdateBackdrop(frame);
            }
            // Live refresh: the band's glass/tint follows desktop changes without Apply.
            // 100 Hz (10ms); UpdateBackdrop drops ticks while a grab is in flight.
            _backdropTimer.Tick += (_, _) =>
            {
                if (IsVisible && Content is SparkFrame frame)
                {
                    UpdateBackdrop(frame);
                }
            };
            _backdropTimer.Start();
        };
    }

    private readonly DispatcherTimer _backdropTimer = new() { Interval = TimeSpan.FromMilliseconds(10) };

    /// <summary>Guards the background grab: ticks are dropped while one is in flight.</summary>
    private bool _backdropBusy;

    /// <summary>Wallpaper write time the current fill was built from; rebuilds happen on change.</summary>
    private DateTime _wallpaperStamp;

    /// <summary>Set by ApplySettings so the next tick rebuilds even without a wallpaper change.</summary>
    private bool _backdropDirty = true;

    public MonitorDescriptor Monitor { get; }

    private void InitializeOverlay()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;

        Win32.ApplyOverlayStyle(hwnd, _settings.ClickThrough);
        Win32.DisableDwmCornerRounding(hwnd);
        Win32.SetWindowPos(hwnd, Win32.HwndTopMost, _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height,
            Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);

        var frame = new SparkFrame
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
        };
        ApplyGeometry(frame);
        Content = frame;

        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
    }

    /// <summary>Physical-pixel knobs converted into WPF units for this monitor's DPI.</summary>
    private void ApplyGeometry(SparkFrame frame)
    {
        double scale = Win32.GetMonitorDpi(_monitor) / 96.0;
        frame.TopThickness = _settings.TopThickness / scale;
        frame.RightThickness = _settings.RightThickness / scale;
        frame.BottomThickness = _settings.BottomThickness / scale;
        frame.LeftThickness = _settings.LeftThickness / scale;
        frame.CornerRadius = _settings.CornerRadius / scale;
        frame.Color = _settings.Color;
        frame.BandOpacity = _settings.Opacity;
    }

    /// <summary>Re-reads the shared settings (GUI Apply): restyle, refill, re-punch click-through.</summary>
    public void ApplySettings()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        Win32.ApplyOverlayStyle(hwnd, _settings.ClickThrough);
        IsHitTestVisible = _settings.ClickThrough;
        if (Content is SparkFrame frame)
        {
            ApplyGeometry(frame);
            _backdropDirty = true;
            UpdateBackdrop(frame);
        }
    }

    /// <summary>
    /// Band fill source selection. With wallpaper colour ON, the wallpaper FILE drives both
    /// the frosted glass (cover-fit downscale + double box blur) and the sampled average
    /// colour, and rebuilds happen only when its write time changes or ApplySettings marks
    /// the fill dirty. With wallpaper colour OFF the frosted glass samples the LIVE screen
    /// continuously (the 10ms timer re-grabs it); the band region and corner slivers are
    /// refilled from clean pixels first so the border cannot feed its own stale frame
    /// back into the blur. Rebuilds run on a pool thread; the finished brush hops back
    /// via the dispatcher.
    /// </summary>
    private void UpdateBackdrop(SparkFrame frame)
    {
        if (!_settings.FrostedGlass && !_settings.WallpaperColor)
        {
            frame.FrostedBackdrop = null;
            frame.Color = _settings.Color;
            return;
        }

        if (_backdropBusy)
        {
            return;
        }

        bool frosted = _settings.FrostedGlass;
        bool sampleColour = _settings.WallpaperColor;

        string? wallpaperPath = null;
        DateTime stamp = DateTime.MinValue;
        if (sampleColour)
        {
            wallpaperPath = WallpaperPath();
            stamp = wallpaperPath is not null && File.Exists(wallpaperPath)
                ? File.GetLastWriteTimeUtc(wallpaperPath)
                : DateTime.MinValue;
            if (!_backdropDirty && stamp == _wallpaperStamp)
            {
                return; // wallpaper unchanged since the current fill was built
            }
        }

        _backdropDirty = false;
        _backdropBusy = true;

        double scale = Win32.GetMonitorDpi(_monitor) / 96.0;
        int tw = Math.Max(1, (int)Math.Round((double)_bounds.Width / scale));
        int th = Math.Max(1, (int)Math.Round((double)_bounds.Height / scale));
        int pw = (int)Math.Ceiling((double)_bounds.Width);
        int ph = (int)Math.Ceiling((double)_bounds.Height);
        int grabLeft = (int)_bounds.Left;
        int grabTop = (int)_bounds.Top;

        Task.Run(() =>
        {
            string? colour = null;
            WriteableBitmap? glass = null;
            try
            {
                if (sampleColour)
                {
                    _wallpaperStamp = stamp;
                    using System.Drawing.Bitmap? dip = BuildWallpaperDip(wallpaperPath, tw, th);
                    if (dip is not null)
                    {
                        colour = AverageColor(dip);
                        if (frosted)
                        {
                            BlurInPlace(dip, 4);
                            BlurInPlace(dip, 4);
                            glass = FreezeGlass(dip, tw, th);
                        }
                    }
                }
                else if (frosted)
                {
                    using System.Drawing.Bitmap src = new(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(src))
                    {
                        g.CopyFromScreen(grabLeft, grabTop, 0, 0, new System.Drawing.Size(pw, ph));
                    }
                    // The overlay is topmost, so the grab sees the band's own previous
                    // frame exactly where the desktop continues underneath. Replace the
                    // band region with edge-extended pixels of the first unoccluded row /
                    // column on each side before blurring: the glass then samples live
                    // desktop colour at the border instead of smearing its own stale frame.
                    ExtendBandFromNeighbors(src);
                    BlurInPlace(src, 4);
                    BlurInPlace(src, 4);
                    using System.Drawing.Bitmap dip = new(tw, th, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(dip))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, new System.Drawing.Rectangle(0, 0, tw, th));
                    }
                    glass = FreezeGlass(dip, tw, th);
                }
            }
            catch (Exception)
            {
                // keep the previous fill on failures
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _backdropBusy = false;
                if (colour is not null)
                {
                    frame.Color = colour;
                }
                // Always assign: a stale backdrop brush from an earlier frosted-glass
                // session would otherwise keep painting a coloured ring after the
                // toggle went off (e.g. with wallpaper colour still on).
                var brush = glass is not null
                    ? new ImageBrush(glass)
                    {
                        Stretch = Stretch.None,
                        Opacity = Math.Clamp(_settings.Opacity, 0.0, 1.0),
                    }
                    : null;
                brush?.Freeze();
                frame.FrostedBackdrop = brush;
            }));
        });
    }

    private static WriteableBitmap FreezeGlass(System.Drawing.Bitmap dip, int tw, int th)
    {
        var glass = new WriteableBitmap(tw, th, 96, 96, PixelFormats.Bgra32, null);
        glass.WritePixels(new Int32Rect(0, 0, tw, th), GetPixels(dip), tw * 4, 0);
        glass.Freeze();
        return glass;
    }



    /// <summary>
    /// The current wallpaper file: <c>WallpaperPath</c> where set, else the theme-transcoded
    /// copy Explorer keeps (what the desktop actually shows), else the legacy registry value.
    /// </summary>
    private static string? WallpaperPath()
    {
        using Microsoft.Win32.RegistryKey? key =
            Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        string? path = key?.GetValue("WallpaperPath") as string;
        if (path is not null)
        {
            return path;
        }

        string transcoded = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\CurrentVersion\Explorer\TranscodedWallpaper.jpg");
        return File.Exists(transcoded) ? transcoded : key?.GetValue("Wallpaper") as string;
    }

    /// <summary>Wallpaper downscaled to DIP monitor size with a cover (fill) fit.</summary>
    private static System.Drawing.Bitmap? BuildWallpaperDip(string? path, int tw, int th)
    {
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        using System.Drawing.Bitmap src = new(path);
        var dip = new System.Drawing.Bitmap(tw, th, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        double s = Math.Max(tw / (double)src.Width, th / (double)src.Height);
        double dw = src.Width * s;
        double dh = src.Height * s;
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(dip))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, new System.Drawing.Rectangle(
                (int)((tw - dw) / 2), (int)((th - dh) / 2), (int)dw, (int)dh));
        }
        return dip;
    }

    /// <summary>Strided (8px) average colour of a grab, as #RRGGBB.</summary>
    private static string AverageColor(System.Drawing.Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        System.Drawing.Imaging.BitmapData data = bmp.LockBits(
            new System.Drawing.Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        long sr = 0, sg = 0, sb = 0;
        int n = 0;
        for (int y = 0; y < h; y += 8)
        {
            IntPtr row = data.Scan0 + y * data.Stride;
            for (int x = 0; x < w; x += 8)
            {
                int pixel = Marshal.ReadInt32(row, x * 4);
                sb += pixel & 0xFF;
                sg += (pixel >> 8) & 0xFF;
                sr += (pixel >> 16) & 0xFF;
                n++;
            }
        }
        bmp.UnlockBits(data);
        if (n == 0)
        {
            return "#000000";
        }

        return $"#{sr / n:X2}{sg / n:X2}{sb / n:X2}";
    }

    /// <summary>
    /// Overwrites the band region (all four edges, physical-pixel thickness from
    /// <see cref="FrameSettings"/>) with the nearest unoccluded row / column of the grab
    /// edge-extended inward, so blurring the live grab cannot smear the band's own pixels.
    /// </summary>
    private void ExtendBandFromNeighbors(System.Drawing.Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        int top = Math.Min(_settings.TopThickness, h - 1);
        int bottom = Math.Min(_settings.BottomThickness, h - 1);
        int left = Math.Min(_settings.LeftThickness, w - 1);
        int right = Math.Min(_settings.RightThickness, w - 1);

        System.Drawing.Imaging.BitmapData data = bmp.LockBits(
            new System.Drawing.Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.ReadWrite,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int[] px = new int[w * h];
        Marshal.Copy(data.Scan0, px, 0, px.Length);

        // Slivers first: the corner regions outside the outer rounded outline show the
        // overlay's own previous frame in the grab, and the band extension sources
        // (first clean row / column of each side) run through those same corner arcs.
        // Refilling each sliver row from a clean pixel past the arc (clamped to the
        // band rows/columns) before the band pass leaves no stale self-pixels for the
        // blur, so colour changes land in one step instead of decaying tick by tick.
        double cap = Math.Min(w, h) / 2.0 - 1.0;
        double roTL = Math.Min(_settings.CornerRadius + Math.Max(top, left), cap);
        double roTR = Math.Min(_settings.CornerRadius + Math.Max(top, right), cap);
        double roBR = Math.Min(_settings.CornerRadius + Math.Max(bottom, right), cap);
        double roBL = Math.Min(_settings.CornerRadius + Math.Max(bottom, left), cap);
        FillCornerSlivers(px, w, h, top, bottom, left, right, roTL, roTR, roBR, roBL);

        int topSrc = top;
        int bottomSrc = h - bottom - 1;
        int leftSrc = left;
        int rightSrc = w - right - 1;
        for (int x = 0; x < w; x++)
        {
            for (int y = 0; y < top; y++)
            {
                px[y * w + x] = px[topSrc * w + x];
            }
            for (int y = h - bottom; y < h; y++)
            {
                px[y * w + x] = px[bottomSrc * w + x];
            }
        }
        for (int y = top; y < h - bottom; y++)
        {
            int row = y * w;
            for (int x = 0; x < left; x++)
            {
                px[row + x] = px[row + leftSrc];
            }
            for (int x = w - right; x < w; x++)
            {
                px[row + x] = px[row + rightSrc];
            }
        }

        Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
    }

    /// <summary>
    /// Refills the four corner slivers (outside the outer rounded outline, radii
    /// roTL/roTR/roBR/roBL in pixels) from clean pixels: rows inside the band use the
    /// extended band rows (top / h-bottom-1), columns use the arc-crossing pixel
    /// clamped to the extended band columns (left / w-right-1).
    /// </summary>
    private static void FillCornerSlivers(int[] px, int w, int h,
        int top, int bottom, int left, int right,
        double roTL, double roTR, double roBR, double roBL)
    {
        void FillRow(int y, int cross, bool fromLeft, int srcRow)
        {
            int row = y * w;
            cross = Math.Clamp(cross, 0, w - 1);
            int srcX = fromLeft ? Math.Max(cross, left) : Math.Min(cross, w - 1 - right);
            int fill = px[srcRow * w + srcX];
            if (fromLeft)
            {
                for (int x = 0; x < cross && x < w; x++)
                {
                    px[row + x] = fill;
                }
            }
            else
            {
                for (int x = cross; x < w; x++)
                {
                    px[row + x] = fill;
                }
            }
        }

        for (int y = 0; y < (int)Math.Ceiling(Math.Max(roTL, roTR)); y++)
        {
            int srcRow = Math.Min(y, top);
            if (y < roTL)
            {
                double dy = roTL - y;
                FillRow(y, (int)Math.Ceiling(roTL - Math.Sqrt(Math.Max(0.0, roTL * roTL - dy * dy))), true, srcRow);
            }
            if (y < roTR)
            {
                double dy = roTR - y;
                FillRow(y, (int)Math.Floor(w - roTR + Math.Sqrt(Math.Max(0.0, roTR * roTR - dy * dy))), false, srcRow);
            }
        }
        for (int y = (int)Math.Floor(h - Math.Max(roBL, roBR)); y < h; y++)
        {
            int srcRow = Math.Max(y, h - bottom - 1);
            if (y >= h - roBL)
            {
                double dy = y - (h - roBL);
                FillRow(y, (int)Math.Ceiling(roBL - Math.Sqrt(Math.Max(0.0, roBL * roBL - dy * dy))), true, srcRow);
            }
            if (y >= h - roBR)
            {
                double dy = y - (h - roBR);
                FillRow(y, (int)Math.Floor(w - roBR + Math.Sqrt(Math.Max(0.0, roBR * roBR - dy * dy))), false, srcRow);
            }
        }
    }

    private static int[] GetPixels(System.Drawing.Bitmap bmp)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        System.Drawing.Imaging.BitmapData data = bmp.LockBits(
            new System.Drawing.Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int[] pixels = new int[w * h];
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        bmp.UnlockBits(data);
        return pixels;
    }

    /// <summary>Separable box blur (radius r) in BGRA integer pixels, two axes, in place.</summary>
    private static void BlurInPlace(System.Drawing.Bitmap bmp, int r)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        System.Drawing.Imaging.BitmapData data = bmp.LockBits(
            new System.Drawing.Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.ReadWrite,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int[] px = new int[w * h];
        Marshal.Copy(data.Scan0, px, 0, px.Length);

        int[] tmp = new int[w * h];
        int span = 2 * r + 1;

        // Horizontal: sliding-window sums per channel with clamped edges.
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            long sa = 0, sr = 0, sg = 0, sb = 0;
            for (int x = -r; x <= r; x++)
            {
                (long a, long rr, long g, long b) = Split(px[row + Math.Clamp(x, 0, w - 1)]);
                sa += a; sr += rr; sg += g; sb += b;
            }
            for (int x = 0; x < w; x++)
            {
                tmp[row + x] = Merge((int)(sa / span), (int)(sr / span), (int)(sg / span), (int)(sb / span));
                if (x + r + 1 < w)
                {
                    (long a, long rr, long g, long b) = Split(px[row + x + r + 1]);
                    sa += a; sr += rr; sg += g; sb += b;
                    (long a2, long rr2, long g2, long b2) = Split(px[row + Math.Clamp(x - r, 0, w - 1)]);
                    sa -= a2; sr -= rr2; sg -= g2; sb -= b2;
                }
            }
        }

        // Vertical: same over tmp back into px.
        for (int x = 0; x < w; x++)
        {
            long sa = 0, sr = 0, sg = 0, sb = 0;
            for (int y = -r; y <= r; y++)
            {
                (long a, long rr, long g, long b) = Split(tmp[Math.Clamp(y, 0, h - 1) * w + x]);
                sa += a; sr += rr; sg += g; sb += b;
            }
            for (int y = 0; y < h; y++)
            {
                px[y * w + x] = Merge((int)(sa / span), (int)(sr / span), (int)(sg / span), (int)(sb / span));
                if (y + r + 1 < h)
                {
                    (long a, long rr, long g, long b) = Split(tmp[Math.Min(y + r + 1, h - 1) * w + x]);
                    sa += a; sr += rr; sg += g; sb += b;
                    (long a2, long rr2, long g2, long b2) = Split(tmp[Math.Clamp(y - r, 0, h - 1) * w + x]);
                    sa -= a2; sr -= rr2; sg -= g2; sb -= b2;
                }
            }
        }

        Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
    }

    private static (long a, long r, long g, long b) Split(int pixel)
        => ((pixel >> 24) & 0xFF, (pixel >> 16) & 0xFF, (pixel >> 8) & 0xFF, pixel & 0xFF);

    private static int Merge(long a, long r, long g, long b)
        => (int)(((a & 0xFF) << 24) | ((r & 0xFF) << 16) | ((g & 0xFF) << 8) | (b & 0xFF));

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_DPICHANGED:
            {
                var suggested = Marshal.PtrToStructure<RECT>(lParam);
                Win32.SetWindowPos(hwnd, Win32.HwndTopMost, suggested.Left, suggested.Top,
                    suggested.Width, suggested.Height, Win32.SWP_NOACTIVATE);
                if (Content is SparkFrame frame)
                {
                    ApplyGeometry(frame);
                }

                handled = true;
                break;
            }

            case WM_DISPLAYCHANGE:
                OverlayManager.Rebuild();
                handled = true;
                break;

            case WM_NCHITTEST when _settings.ClickThrough:
                // Fallback for compositing paths that ignore WS_EX_TRANSPARENT.
                handled = true;
                break;
        }

        return IntPtr.Zero;
    }
}