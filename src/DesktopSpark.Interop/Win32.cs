using System.Runtime.InteropServices;

namespace DesktopSpark.Interop;

/// <summary>Win32 rectangle, in physical pixels.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct RECT
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;

    public readonly WinRect ToRect() => new(Left, Top, Right - Left, Bottom - Top);
}

/// <summary>Rectangle with left/top plus size.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct WinRect
{
    public readonly int Left;
    public readonly int Top;
    public readonly int Width;
    public readonly int Height;

    public WinRect(int left, int top, int width, int height)
    {
        Left = left;
        Top = top;
        Width = width;
        Height = height;
    }
}

/// <summary>Window extended styles, layered-window and DPI helpers used by the overlay windows.</summary>
public static class Win32
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int HWND_TOPMOST = -1;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;

    public const int MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFOEX
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX info);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("shcore.dll")]
    public static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hWnd);

    /// <summary>Applies the overlay style: topmost, click-through, no taskbar button, never activates.</summary>
    public static void ApplyOverlayStyle(IntPtr hwnd, bool clickThrough)
    {
        IntPtr ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        ex = new IntPtr(ex.ToInt64() | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        if (clickThrough)
        {
            ex = new IntPtr(ex.ToInt64() | WS_EX_TRANSPARENT);
        }
        else
        {
            ex = new IntPtr(ex.ToInt64() & ~WS_EX_TRANSPARENT);
        }

        SetWindowLongPtr(hwnd, GWL_EXSTYLE, ex);
        SetWindowPos(hwnd, new IntPtr(HWND_TOPMOST), 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>Physical-pixel rect of the monitor the window is on (MONITOR_DEFAULTTONEAREST).</summary>
    public static WinRect GetMonitorBoundsForWindow(IntPtr hwnd)
    {
        IntPtr hmon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        return GetMonitorBounds(hmon);
    }

    public static WinRect GetMonitorBounds(IntPtr hmon)
    {
        var info = new MONITORINFOEX { cbSize = (uint)Marshal.SizeOf<MONITORINFOEX>() };
        return GetMonitorInfo(hmon, ref info) ? info.rcMonitor.ToRect() : default;
    }

    public static uint GetMonitorDpi(IntPtr hmon)
    {
        if (GetDpiForMonitor(hmon, 2 /* MDT_EFFECTIVE_DPI */, out uint dpiX, out uint dpiY) != 0)
        {
            return 96;
        }

        return dpiX == 0 ? dpiY : dpiX;
    }

    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const int DWMWCP_DONOTROUND = 1;

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    public static void DisableDwmCornerRounding(IntPtr hwnd)
    {
        int value = DWMWCP_DONOTROUND;
        _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref value, sizeof(int));
    }

    public static readonly IntPtr HwndTopMost = new(HWND_TOPMOST);
    public const uint HTTRANSPARENT = unchecked((uint)-1);
}

/// <summary>Every monitor the process sees, in physical pixels.</summary>
public sealed record MonitorDescriptor(IntPtr Handle, string DeviceName, WinRect Bounds, uint Dpi)
{
    public override string ToString() => $"{DeviceName} {Bounds.Width}x{Bounds.Height} @{Dpi}dpi";
}

public static class Monitors
{
    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, ref RECT rect, IntPtr data);

    public static IReadOnlyList<MonitorDescriptor> GetAll()
    {
        var list = new List<MonitorDescriptor>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero,
            (IntPtr hmon, IntPtr _, ref RECT _, IntPtr __) =>
            {
                var info = new Win32.MONITORINFOEX
                {
                    cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFOEX>()
                };
                if (Win32.GetMonitorInfo(hmon, ref info))
                {
                    list.Add(new MonitorDescriptor(hmon, info.szDevice, info.rcMonitor.ToRect(), Win32.GetMonitorDpi(hmon)));
                }

                return true;
            },
            IntPtr.Zero);
        return list;
    }
}
