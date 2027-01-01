using System.Windows;
using DesktopSpark.Interop;
using WinForms = System.Windows.Forms;

namespace DesktopSpark.App;

public partial class App : System.Windows.Application
{
    private WinForms.NotifyIcon? _trayIcon;
    private HotkeyService? _hotkeys;
    private SettingsWindow? _settingsWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
            System.IO.File.AppendAllText(@"C:\Users\u\AppData\Local\Temp\opencode\spark_crash.log",
                args.Exception + "\n----\n");

        FrameSettings settings = FrameSettings.Load();
        OverlayManager.ShowAll(settings);

        _hotkeys = new HotkeyService();
        _hotkeys.ToggleRequested += OverlayManager.ToggleVisibility;
        _hotkeys.SettingsRequested += ShowSettings;

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("DesktopSpark (Ctrl+Alt+V toggle frame)", null, null);
        menu.Items.Add("Settings (Ctrl+Alt+F)", null, (_, _) => ShowSettings());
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

    private void ShowSettings()
    {
        try
        {
            ShowSettingsCore();
        }
        catch (Exception ex)
        {
            System.IO.File.AppendAllText(@"C:\Users\u\AppData\Local\Temp\opencode\spark_crash.log",
                "ShowSettings: " + ex + "\n----\n");
        }
    }

    private void ShowSettingsCore()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow();
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        if (!_settingsWindow.IsVisible)
        {
            _settingsWindow.Show();
        }

        _settingsWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _settingsWindow?.Close();
        _hotkeys?.Dispose();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}