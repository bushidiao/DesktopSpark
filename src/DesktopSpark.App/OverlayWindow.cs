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
            // Wall-colour fills follow wallpaper file changes without Apply; the frosted
            // glass is DWM blur-behind and needs no tick. 100 Hz (10ms) polling.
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
        frame.ApiBlur = _settings.FrostedGlass;

        // Frosted glass = DWM blur-behind over the band + corner slivers: composition-time
        // blur of whatever is under the window, every frame, no CPU grab and no lag.
        Win32.ApplyBlurBehind(new WindowInteropHelper(this).Handle, _settings.FrostedGlass, BuildBandRegion());
    }

    private IntPtr _blurRegion;

    /// <summary>
    /// HRGN of the band plus corner slivers (window rect minus the rounded inner hole) in
    /// physical pixels: the DWM blur-behind region. Replaces the previous GDI region.
    /// </summary>
    private IntPtr BuildBandRegion()
    {
        int pw = (int)Math.Ceiling((double)_bounds.Width);
        int ph = (int)Math.Ceiling((double)_bounds.Height);
        int top = Math.Max(0, _settings.TopThickness);
        int right = Math.Max(0, _settings.RightThickness);
        int bottom = Math.Max(0, _settings.BottomThickness);
        int left = Math.Max(0, _settings.LeftThickness);
        int iw = Math.Max(1, pw - left - right);
        int ih = Math.Max(1, ph - top - bottom);
        int dia = Math.Max(1, (int)Math.Round(Math.Min(_settings.CornerRadius, Math.Min(iw, ih) / 2.0) * 2));

        if (_blurRegion != IntPtr.Zero)
        {
            Win32.DeleteObject(_blurRegion);
            _blurRegion = IntPtr.Zero;
        }

        IntPtr outer = Win32.CreateRectRgn(0, 0, pw, ph);
        IntPtr inner = Win32.CreateRoundRectRgn(left, top, left + iw, top + ih, dia, dia);
        Win32.CombineRgn(outer, outer, inner, Win32.RGN_DIFF);
        Win32.DeleteObject(inner);
        _blurRegion = outer;
        return outer;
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
    /// Band fill source selection. The frosted glass is DWM blur-behind (see ApplyGeometry):
    /// the compositor blurs everything under the window every frame, the WPF band and
    /// slivers stay transparent (ApiBlur) and no CPU grab runs. Otherwise, with wallpaper
    /// colour ON the wallpaper FILE supplies the sampled average colour of the solid band
    /// (cover-fit downscale + strided average, rebuilt only when its write time changes or
    /// ApplySettings marks the fill dirty); with wallpaper colour OFF the band keeps the
    /// configured colour. Rebuilds run on a pool thread; the result hops via the dispatcher.
    /// </summary>
    private void UpdateBackdrop(SparkFrame frame)
    {
        if (_settings.FrostedGlass)
        {
            frame.ApiBlur = true;
            frame.FrostedBackdrop = null;
            return;
        }

        frame.ApiBlur = false;
        if (!_settings.WallpaperColor)
        {
            frame.FrostedBackdrop = null;
            frame.Color = _settings.Color;
            return;
        }

        if (_backdropBusy)
        {
            return;
        }

        string? wallpaperPath = WallpaperPath();
        DateTime stamp = wallpaperPath is not null && File.Exists(wallpaperPath)
            ? File.GetLastWriteTimeUtc(wallpaperPath)
            : DateTime.MinValue;
        if (!_backdropDirty && stamp == _wallpaperStamp)
        {
            return; // wallpaper unchanged since the current fill was built
        }

        _backdropDirty = false;
        _backdropBusy = true;

        double scale = Win32.GetMonitorDpi(_monitor) / 96.0;
        int tw = Math.Max(1, (int)Math.Round((double)_bounds.Width / scale));
        int th = Math.Max(1, (int)Math.Round((double)_bounds.Height / scale));

        Task.Run(() =>
        {
            string? colour = null;
            try
            {
                _wallpaperStamp = stamp;
                using System.Drawing.Bitmap? dip = BuildWallpaperDip(wallpaperPath, tw, th);
                if (dip is not null)
                {
                    colour = AverageColor(dip);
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
                frame.FrostedBackdrop = null;
            }));
        });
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