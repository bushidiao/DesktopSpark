using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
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
    }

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
        }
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