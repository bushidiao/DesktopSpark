using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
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

    // Live settings reference (not a captured instance): a config import swaps
    // OverlayManager.Settings to a freshly loaded instance, and every overlay must render the
    // current one so subsequent GUI edits apply without a window rebuild.
    private FrameSettings Settings => OverlayManager.Settings;
    private readonly WinRect _bounds;
    private readonly IntPtr _monitor;
    private WidgetLayer? _widgets;

    public OverlayWindow(FrameSettings settings, MonitorDescriptor monitor)
    {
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
        IsHitTestVisible = Settings.EffectiveProfile(OverlayManager.FocusKey).ClickThrough;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;

        SourceInitialized += (_, _) => InitializeOverlay();
        // Widget hosts follow the overlay's visibility (Ctrl+Alt+V); the initial false→true
        // transition is harmless because hosts are only created in InitializeOverlay.
        IsVisibleChanged += (_, _) => _widgets?.SetVisible(IsVisible);
        Closed += (_, _) => _widgets?.Dispose();
        Loaded += (_, _) =>
        {
            if (Content is SparkFrame frame)
            {
                UpdateSampledColor(frame);
            }
            // Live refresh: the sampled wallpaper colour follows desktop changes without
            // Apply. 100 Hz (10ms); the sampler drops ticks while a grab is in flight.
            _backdropTimer.Tick += (_, _) =>
            {
                if (IsVisible && Content is SparkFrame frame)
                {
                    UpdateSampledColor(frame);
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

        Win32.DisableDwmCornerRounding(hwnd);
        Win32.SetWindowPos(hwnd, Win32.HwndTopMost, _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height,
            Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);

        var frame = new SparkFrame
        {
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _widgets = new WidgetLayer(Monitor, _bounds);
        ApplyProfile(frame, animateThickness: false);
        Content = frame;

        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
    }

    /// <summary>
    /// Applies the profile for the current focus key (app plan → desktop plan → default)
    /// as a whole: click-through style + hit test, per-side thickness (physical px → WPF
    /// units for this monitor's DPI; animate routes the change through the MD3E spatial
    /// curve), corner radius, band opacity and colour — the sampled wallpaper colour when
    /// the profile asks for it, else the profile's own colour.
    /// </summary>
    private void ApplyProfile(SparkFrame frame, bool animateThickness, bool pulse = false)
    {
        Profile profile = Settings.EffectiveProfile(OverlayManager.FocusKey);

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        Win32.ApplyOverlayStyle(hwnd, profile.ClickThrough);
        IsHitTestVisible = profile.ClickThrough;

        double scale = Win32.GetMonitorDpi(_monitor) / 96.0;
        frame.SetThickness(
            profile.TopThickness / scale,
            profile.RightThickness / scale,
            profile.BottomThickness / scale,
            profile.LeftThickness / scale,
            animateThickness);
        frame.SetCornerRadius(
            profile.EffectiveCornerRadiusTopLeft / scale,
            profile.EffectiveCornerRadiusTopRight / scale,
            profile.EffectiveCornerRadiusBottomRight / scale,
            profile.EffectiveCornerRadiusBottomLeft / scale,
            animateThickness);
        frame.BandOpacity = profile.Opacity;
        if (!profile.WallpaperColor)
        {
            frame.Color = profile.Color;
        }

        // Widgets always render with the live band colour (profile colour, or the last
        // wallpaper sample while sampling is on) and follow thickness changes.
        _widgets?.UpdateColor(frame.Color);
        _widgets?.Sync(profile, animateThickness, pulse);
    }

    /// <summary>Focus changed: re-applies the whole profile for the new focus key (thickness animated).</summary>
    internal void RefreshFocus()
    {
        if (Content is SparkFrame frame)
        {
            ApplyProfile(frame, animateThickness: true, pulse: true);
        }
    }

    /// <summary>Re-reads the shared settings (GUI Apply): restyle, refill, re-punch click-through.</summary>
    public void ApplySettings()
    {
        if (Content is SparkFrame frame)
        {
            ApplyProfile(frame, animateThickness: true, pulse: true);
            _backdropDirty = true;
            UpdateSampledColor(frame);
        }
    }

    /// <summary>
    /// Wallpaper colour sampling: with 壁纸取色 ON the wallpaper FILE drives the band
    /// colour (cover-fit downscale + strided average); rebuilds happen only when its
    /// write time changes or ApplySettings marks the fill dirty. Rebuilds run on a pool
    /// thread; the sampled colour hops back via the dispatcher.
    /// </summary>
    private void UpdateSampledColor(SparkFrame frame)
    {
        Profile profile = Settings.EffectiveProfile(OverlayManager.FocusKey);
        if (!profile.WallpaperColor)
        {
            frame.Color = profile.Color;
            _widgets?.UpdateColor(frame.Color);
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
            return; // wallpaper unchanged since the current colour was sampled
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
                // keep the previous colour on failures
            }

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _backdropBusy = false;
                if (colour is not null)
                {
                    frame.Color = colour;
                    _widgets?.UpdateColor(colour);
                }
            }));
        });
    }

    /// <summary>
    /// Samples the wallpaper average colour (as #RRGGBB) at the first overlay's monitor
    /// size, for the settings GUI's dynamic theme; null when no wallpaper resolves.
    /// </summary>
    internal static string? SampleWallpaperAverageColor()
    {
        OverlayWindow? first = OverlayManager.OpenWindows.Count > 0
            ? OverlayManager.OpenWindows[0]
            : null;
        MonitorDescriptor monitor = first?.Monitor ?? Monitors.GetAll()[0];
        WinRect bounds = monitor.Bounds;
        double scale = Win32.GetMonitorDpi(monitor.Handle) / 96.0;
        int tw = Math.Max(1, (int)Math.Round((double)bounds.Width / scale));
        int th = Math.Max(1, (int)Math.Round((double)bounds.Height / scale));
        using System.Drawing.Bitmap? dip = BuildWallpaperDip(WallpaperPath(), tw, th);
        return dip is not null ? AverageColor(dip) : null;
    }



    /// <summary>
    /// The current wallpaper file: <c>WallpaperPath</c> where set, else the theme-transcoded
    /// copy Explorer keeps (what the desktop actually shows), else the legacy registry value.
    /// Empty/whitespace registry values count as unset.
    /// </summary>
    private static string? WallpaperPath()
    {
        using Microsoft.Win32.RegistryKey? key =
            Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        string? path = key?.GetValue("WallpaperPath") as string;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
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
                    ApplyProfile(frame, animateThickness: false);
                }

                handled = true;
                break;
            }

            case WM_DISPLAYCHANGE:
                OverlayManager.Rebuild();
                handled = true;
                break;

            case WM_NCHITTEST when Settings.EffectiveProfile(OverlayManager.FocusKey).ClickThrough:
                // Fallback for compositing paths that ignore WS_EX_TRANSPARENT.
                handled = true;
                break;
        }

        return IntPtr.Zero;
    }
}