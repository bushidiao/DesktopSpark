using System.Windows;
using DesktopSpark.Interop;
using WinForms = System.Windows.Forms;

namespace DesktopSpark.App;

public partial class App : System.Windows.Application
{
    private WinForms.NotifyIcon? _trayIcon;
    private WinForms.ToolStripMenuItem? _trayToggleItem;
    private WinForms.ToolStripMenuItem? _traySettingsItem;
    private WinForms.ToolStripMenuItem? _trayExitItem;
    private HotkeyService? _hotkeys;
    private FocusTracker? _focusTracker;
    private SettingsWindow? _settingsWindow;
    private AppSettingsWindow? _appSettingsWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
            System.IO.File.AppendAllText(@"C:\Users\u\AppData\Local\Temp\opencode\spark_crash.log",
                args.Exception + "\n----\n");

        FrameSettings settings = FrameSettings.Load();
        Lang.Set(settings.Language);
        WidgetRegistry.LoadAll();
        OverlayManager.ShowAll(settings);

        // Per-app focus tracking: seed the overlays with the current focus key, then
        // keep them in sync with focus changes.
        _focusTracker = new FocusTracker();
        OverlayManager.OnFocusChanged(_focusTracker.CurrentKey);
        _focusTracker.Changed += key => OverlayManager.OnFocusChanged(key);

        // Start-with-Windows: HKCU Run value pointing at this exe, re-registered on every
        // start so the path stays correct after moves/updates.
        Microsoft.Win32.Registry.CurrentUser
            .CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")
            ?.SetValue("DesktopSpark", $"\"{Environment.ProcessPath}\"");

        _hotkeys = new HotkeyService();
        _hotkeys.ToggleRequested += OverlayManager.ToggleVisibility;
        _hotkeys.SettingsRequested += ShowSettings;

        var menu = new WinForms.ContextMenuStrip();
        _trayToggleItem = new WinForms.ToolStripMenuItem(TrayToggleText());
        _traySettingsItem = new WinForms.ToolStripMenuItem(TraySettingsText());
        _trayExitItem = new WinForms.ToolStripMenuItem(TrayExitText());
        _traySettingsItem.Click += (_, _) => ShowSettings();
        _trayExitItem.Click += (_, _) => Shutdown();
        menu.Items.Add(_trayToggleItem);
        menu.Items.Add(_traySettingsItem);
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(_trayExitItem);
        Lang.Changed += UpdateTrayTexts;

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = "DesktopSpark",
            Visible = true,
            ContextMenuStrip = menu,
        };
    }

    private static string TrayToggleText() =>
        Lang.T("DesktopSpark（Ctrl+Alt+V 切换边框）", "DesktopSpark (Ctrl+Alt+V toggle frame)");

    private static string TraySettingsText() =>
        Lang.T("设置（Ctrl+Alt+F）", "Settings (Ctrl+Alt+F)");

    private static string TrayExitText() =>
        Lang.T("退出", "Exit");

    private void UpdateTrayTexts()
    {
        _trayToggleItem.Text = TrayToggleText();
        _traySettingsItem.Text = TraySettingsText();
        _trayExitItem.Text = TrayExitText();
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

    internal void ShowAppSettings()
    {
        if (_appSettingsWindow is null)
        {
            _appSettingsWindow = new AppSettingsWindow();
            _appSettingsWindow.Closed += (_, _) => _appSettingsWindow = null;
        }

        if (!_appSettingsWindow.IsVisible)
        {
            _appSettingsWindow.Show();
        }

        _appSettingsWindow.Activate();
    }

    private void ShowSettingsCore()
    {
        // A config import from the app-settings dialog hot-reloads this dialog when it is open.
        AppSettingsWindow.ConfigImported = () => _settingsWindow?.ReloadFromConfig();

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
        _focusTracker?.Dispose();
        _hotkeys?.Dispose();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}