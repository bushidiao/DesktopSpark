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
            // >=10 Hz; UpdateBackdrop drops ticks while a grab is in flight.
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

    private readonly DispatcherTimer _backdropTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };

    /// <summary>Guards the background grab: ticks are dropped while one is in flight.</summary>
    private bool _backdropBusy;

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
            UpdateBackdrop(frame);
        }
    }

    /// <summary>
    /// Frosted-glass backdrop: grab the desktop behind this monitor, box-blur it twice,
    /// rescale to DIP space and hand the result to <see cref="SparkFrame"/> as an image fill.
    /// The strided average colour of the same grab feeds <see cref="SparkFrame.Color"/> when
    /// wallpaper-colour mode is on. Re-run on a timer so the band follows the desktop.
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
        _backdropBusy = true;

        bool frosted = _settings.FrostedGlass;
        bool sampleColour = _settings.WallpaperColor;
        int pw = (int)Math.Ceiling((double)_bounds.Width);
        int ph = (int)Math.Ceiling((double)_bounds.Height);
        int grabLeft = (int)_bounds.Left;
        int grabTop = (int)_bounds.Top;
        double scale = Win32.GetMonitorDpi(_monitor) / 96.0;

        // Capture + blur off the UI thread (full-screen blur at 10 Hz would otherwise
        // saturate it and stutter the settings dialog); only the finished brush hops back.
        Task.Run(() =>
        {
            string? colour = null;
            WriteableBitmap? glass = null;
            try
            {
                using System.Drawing.Bitmap src = new(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(src))
                {
                    g.CopyFromScreen(grabLeft, grabTop, 0, 0, new System.Drawing.Size(pw, ph));
                }

                string average = AverageColor(src);
                if (sampleColour)
                {
                    colour = average;
                }

                if (frosted)
                {
                    // The grab includes the band we draw on top of the desktop: replace those
                    // pixels with the average colour so the glass never samples its own border.
                    PaintBandWithAverage(src, average);
                    BlurInPlace(src, 4);
                    BlurInPlace(src, 4);

                    int tw = Math.Max(1, (int)Math.Round(pw / scale));
                    int th = Math.Max(1, (int)Math.Round(ph / scale));
                    using System.Drawing.Bitmap dip = new(tw, th, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(dip))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, new System.Drawing.Rectangle(0, 0, tw, th));
                    }

                    glass = new WriteableBitmap(tw, th, 96, 96, PixelFormats.Bgra32, null);
                    glass.WritePixels(new Int32Rect(0, 0, tw, th), GetPixels(dip), tw * 4, 0);
                    glass.Freeze();
                }
            }
            catch (Exception)
            {
                // keep the previous fill on capture failures
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _backdropBusy = false;
                if (colour is not null)
                {
                    frame.Color = colour;
                }
                if (glass is not null)
                {
                    var brush = new ImageBrush(glass) { Stretch = Stretch.None };
                    brush.Freeze();
                    frame.FrostedBackdrop = brush;
                }
            }));
        });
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
    /// Overwrites the border band's own pixels (all four edges, physical-pixel thickness from
    /// <see cref="FrameSettings"/>) with one colour, so a later blur of the grab cannot pick
    /// up the band the overlay draws on top of the desktop.
    /// </summary>
    private void PaintBandWithAverage(System.Drawing.Bitmap bmp, string color)
    {
        int w = bmp.Width;
        int h = bmp.Height;
        int top = _settings.TopThickness;
        int right = _settings.RightThickness;
        int bottom = _settings.BottomThickness;
        int left = _settings.LeftThickness;

        int r = Convert.ToInt32(color.Substring(1, 2), 16);
        int g = Convert.ToInt32(color.Substring(3, 2), 16);
        int b = Convert.ToInt32(color.Substring(5, 2), 16);
        int bgra = unchecked((int)(0xFF000000u | (uint)(r << 16) | (uint)(g << 8) | (uint)b));

        System.Drawing.Imaging.BitmapData data = bmp.LockBits(
            new System.Drawing.Rectangle(0, 0, w, h),
            System.Drawing.Imaging.ImageLockMode.ReadWrite,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        int[] px = new int[w * h];
        Marshal.Copy(data.Scan0, px, 0, px.Length);
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            bool edgeRow = y < top || y >= h - bottom;
            for (int x = 0; x < w; x++)
            {
                if (edgeRow || x < left || x >= w - right)
                {
                    px[row + x] = bgra;
                }
            }
        }
        Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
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