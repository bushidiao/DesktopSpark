using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace DesktopSpark.App;

/// <summary>
/// Global hotkeys registered on a hidden message window.
/// P0: Ctrl+Alt+V toggles frame visibility (PLAN.md 3.4).
/// </summary>
public sealed class HotkeyService : IDisposable
{
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const int WM_HOTKEY = 0x0312;
    private const uint VK_V = 0x56;
    private const uint VK_F = 0x46;
    private const int ToggleId = 1;
    private const int SettingsId = 2;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _source = new(new HwndSourceParameters("DesktopSparkHotkeys")
    {
        WindowStyle = 0, // borderless, sizeless: a pure message-window hotkey sink
        Width = 0,
        Height = 0,
    });

    public event Action? ToggleRequested;
    public event Action? SettingsRequested;

    public HotkeyService()
    {
        _source.AddHook(WndProc);
        RegisterHotKey(_source.Handle, ToggleId, MOD_CONTROL | MOD_ALT, VK_V);
        RegisterHotKey(_source.Handle, SettingsId, MOD_CONTROL | MOD_ALT, VK_F);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            switch (wParam.ToInt32())
            {
                case ToggleId:
                    ToggleRequested?.Invoke();
                    handled = true;
                    break;
                case SettingsId:
                    SettingsRequested?.Invoke();
                    handled = true;
                    break;
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        UnregisterHotKey(_source.Handle, ToggleId);
        UnregisterHotKey(_source.Handle, SettingsId);
        _source.Dispose();
    }
}