using System.Windows;
using DesktopSpark.Interop;
using WinForms = System.Windows.Forms;

namespace DesktopSpark.App;

public partial class App : System.Windows.Application
{
    private WinForms.NotifyIcon? _trayIcon;
    private HotkeyService? _hotkeys;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        FrameSettings settings = FrameSettings.Load();
        OverlayManager.ShowAll(settings);

        _hotkeys = new HotkeyService();
        _hotkeys.ToggleRequested += OverlayManager.ToggleVisibility;

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("DesktopSpark P0 (Ctrl+Alt+V toggle)", null, null);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => Shutdown());

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "DesktopSpark",
            Visible = true,
            ContextMenuStrip = menu,
        };
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}