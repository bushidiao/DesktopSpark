using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Animation;

namespace DesktopSpark.App;

/// <summary>
/// App-settings dialog: UI language switch (persisted to config.json, live-applied via
/// <see cref="Lang.Changed"/>), version and config path. Same M3 dialog shell, motion and
/// sampled-wallpaper theme as the border settings dialog.
/// </summary>
public partial class AppSettingsWindow : Window
{
    /// <summary>
    /// Invoked after a successful config import so the border settings dialog can reload
    /// its fields from the new config; wired by <see cref="App.ShowSettingsCore"/>.
    /// </summary>
    public static Action? ConfigImported;

    public AppSettingsWindow()
    {
        InitializeComponent();
        // Baseline scheme roles follow the Windows app-mode setting (light/dark); added after
        // InitializeComponent because the generated code replaces Window.Resources.
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(M3Theme.IsLightTheme() ? "/Themes/M3Roles.Light.xaml" : "/Themes/M3Roles.Dark.xaml", UriKind.RelativeOrAbsolute),
        });
        LoadFromSettings();
        ApplyLanguage();
        Lang.Changed += ApplyLanguage;
        LanguageCombo.SelectionChanged += (_, _) => SaveLanguage();
        M3Theme.Apply(this);
        Loaded += (_, _) => PlayEntrance();
    }

    private FrameSettings Settings => OverlayManager.Settings;

    private void LoadFromSettings()
    {
        LanguageCombo.SelectedIndex = Lang.IsEnglish ? 1 : 0;
        string version =
            System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        AboutLineText.Text = $"DesktopSpark {version} By Bushidiao";
        ConfigPathText.Text = FrameSettings.ConfigPath;
    }

    private void SaveLanguage()
    {
        string code = LanguageCombo.SelectedIndex == 1 ? "en" : "zh";
        Settings.Language = code;
        Settings.Save(FrameSettings.ConfigPath);
        Lang.Set(code);
    }

    private void ApplyLanguage()
    {
        TitleText.Text = Lang.T("软件设置", "App Settings");
        LangLabel.Text = Lang.T("语言", "Language");
        ConfigSectionHeader.Text = Lang.T("配置", "Config");
        UpdateVersionSectionHeader.Text = Lang.T("关于", "About");
        ConfigLabel.Text = Lang.T("配置文件", "Config file");
        DeleteConfigButton.ToolTip = Lang.T("删除配置文件", "Delete config file");
        UpdateLabel.Text = Lang.T("更新", "Update");
        CheckUpdateButton.Content = Lang.T("检查更新", "Check for updates");
        BackupLabel.Text = Lang.T("配置备份", "Config backup");
        ImportPathLabel.Text = Lang.T("配置路径", "Config path");
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ImportPathBox,
            Lang.T("配置文件完整路径(回车导入;留空用浏览)", "Full path to config file (Enter to import; empty = browse)"));
        BrowseButton.Content = Lang.T("浏览", "Browse");
        ExportButton.Content = Lang.T("导出", "Export");
        CloseContentButton.Content = Lang.T("关闭", "Close");
        GithubButton.ToolTip = Lang.T("GitHub 仓库", "GitHub repo");
    }

    /// <summary>
    /// Nightly update check: compare the rolling `nightly` release publish time with the
    /// on-disk exe write time; when newer, download + extract the matching asset zip and
    /// hand off to the detached replace-and-relaunch script (the running exe is locked).
    /// </summary>
    private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdateButton.IsEnabled = false;
        UpdateStatusText.Text = Lang.T("检查中…", "Checking…");
        try
        {
            UpdateService.ReleaseInfo? info = await UpdateService.CheckAsync();
            if (info is null)
            {
                UpdateStatusText.Text = Lang.T("未找到 nightly release", "No nightly release found");
            }
            else if (info.IsNewer)
            {
                UpdateStatusText.Text = string.Format(
                    Lang.T("下载 {0}…", "Downloading {0}…"), info.AssetName);
                await UpdateService.InstallAsync(info);
                UpdateStatusText.Text = Lang.T("安装中,即将重启…", "Installing, restarting…");
            }
            else
            {
                UpdateStatusText.Text = string.Format(
                    Lang.T("已是最新(nightly {0:yyyy-MM-dd})", "Up to date (nightly {0:yyyy-MM-dd})"),
                    info.PublishedUtc.ToLocalTime());
            }
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = string.Format(
                Lang.T("检查失败: {0}", "Check failed: {0}"), ex.Message);
        }
        finally
        {
            CheckUpdateButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// Config export: byte-exact copy of the live config.json to a user-chosen file
    /// (timestamped default name, My Documents as the starting folder); the result is
    /// reported in <see cref="BackupStatusText"/>.
    /// </summary>
    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        string configPath = FrameSettings.ConfigPath;
        if (!File.Exists(configPath))
        {
            BackupStatusText.Text = Lang.T("配置文件尚不存在", "Config file does not exist yet");
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON (*.json)|*.json",
            FileName = $"DesktopSpark-config-{DateTime.Now:yyyyMMdd-HHmmss}.json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        bool? ok = null;
        try { ok = dialog.ShowDialog(); }
        catch (Exception ex)
        {
            BackupStatusText.Text = string.Format(
                Lang.T("导出失败: 对话框无法打开 {0}", "Export failed: dialog unavailable {0}"), ex.Message);
            return;
        }
        if (ok != true)
        {
            return;
        }

        try
        {
            using (FileStream source = File.Open(configPath, FileMode.Open, FileAccess.Read))
            using (FileStream target = File.Create(dialog.FileName))
            {
                source.CopyTo(target);
            }

            BackupStatusText.Text = string.Format(
                Lang.T("已导出到 {0}", "Exported to {0}"), dialog.FileName);
        }
        catch (Exception ex)
        {
            BackupStatusText.Text = string.Format(
                Lang.T("导出失败: {0}", "Export failed: {0}"), ex.Message);
        }
    }

    /// <summary>
    /// Deletes the active config file, resets the active location to the conventional AppData
    /// default and recreates an empty default config there; live settings hot-reload and the
    /// border settings dialog is notified exactly like an import.
    /// </summary>
    private void DeleteConfigButton_Click(object sender, RoutedEventArgs e)
    {
        string active = FrameSettings.ConfigPath;
        try
        {
            if (File.Exists(active))
            {
                File.Delete(active);
            }
        }
        catch (Exception ex)
        {
            BackupStatusText.Text = string.Format(
                Lang.T("删除失败: {0}", "Delete failed: {0}"), ex.Message);
            return;
        }

        try
        {
            FrameSettings.SetConfigPath(FrameSettings.DefaultConfigPath);
            FrameSettings loaded = FrameSettings.Load(); // missing file -> empty default written
            OverlayManager.ApplySettings(loaded);
            Lang.Set(loaded.Language);
            ConfigPathText.Text = FrameSettings.ConfigPath;
            ImportPathBox.Text = "";
            ConfigImported?.Invoke();
            BackupStatusText.Text = Lang.T("已删除并重建默认配置", "Deleted; default config recreated");
        }
        catch (Exception ex)
        {
            BackupStatusText.Text = string.Format(
                Lang.T("重建默认配置失败: {0}", "Failed to recreate default config: {0}"), ex.Message);
        }
    }

    /// <summary>
    /// Config import from a freely chosen location: validates the file as a DesktopSpark config
    /// (root object with the new-schema "default" profile or legacy flat knobs) — creating an
    /// empty default config at the location first when no file exists there — then makes that
    /// file the <b>active</b> config (<see cref="FrameSettings.SetConfigPath"/>): it is read now
    /// and written back to on every future change, and the choice persists across restarts. The
    /// previously active config is backed up to &lt;path&gt;.bak before switching. Live settings
    /// are hot-reloaded (every overlay refreshes, the language follows the imported file) and the
    /// border settings dialog is notified through <see cref="ConfigImported"/>.
    /// </summary>
    /// <summary>Enter in the path box applies immediately.</summary>
    private void ImportPathBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter || e.Key == System.Windows.Input.Key.Return)
        {
            ApplyImport();
        }
    }

    /// <summary>Browse picks a file, fills the path box, and applies it right away.</summary>
    private void BrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "JSON (*.json)|*.json|所有文件 (*.*)|*.*",
        };
        bool? ok = null;
        try
        {
            ok = dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            BackupStatusText.Text = string.Format(
                Lang.T("导入失败: 对话框无法打开 {0}", "Import failed: dialog unavailable {0}"), ex.Message);
            return;
        }
        if (ok == true)
        {
            ImportPathBox.Text = dialog.FileName;
            ApplyImport();
        }
    }

    private void ApplyImport()
    {
        string previousActive = FrameSettings.ConfigPath;
        string sourcePath;

        // A typed/pasted full path wins; only fall back to the browse dialog when it is empty.
        string typed = ImportPathBox.Text.Trim().Trim('"');
        if (typed.Length > 0)
        {
            sourcePath = typed;

            // No config file at the chosen location: create an empty (default) config there
            // so the location becomes usable immediately.
            if (!File.Exists(sourcePath))
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
                    new FrameSettings().Save(sourcePath);
                }
                catch (Exception ex)
                {
                    BackupStatusText.Text = string.Format(
                        Lang.T("创建空配置失败: {0}", "Failed to create empty config: {0}"), ex.Message);
                    return;
                }
            }
        }
        else
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "JSON (*.json)|*.json|所有文件 (*.*)|*.*",
            };
            bool? ok = null;
            try
            {
                // No owner window: a transparent Topmost owner renders the modal dialog
                // unreliably (it can appear off-screen or fail to activate). A parameterless
                // ShowDialog owns itself to the desktop and always surfaces.
                ok = dialog.ShowDialog();
            }
            catch (Exception ex)
            {
                BackupStatusText.Text = string.Format(
                    Lang.T("导入失败: 对话框无法打开 {0}", "Import failed: dialog unavailable {0}"), ex.Message);
                return;
            }
            if (ok != true)
            {
                return;
            }
            sourcePath = dialog.FileName;
        }

        bool sameFile = string.Equals(
            Path.GetFullPath(sourcePath), Path.GetFullPath(previousActive),
            StringComparison.OrdinalIgnoreCase);

        try
        {
            string json = File.ReadAllText(sourcePath);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            bool knownSchema = root.ValueKind == JsonValueKind.Object &&
                (HasRootProperty(root, "default") ||
                 HasRootProperty(root, "thickness") ||
                 HasRootProperty(root, "cornerRadius"));
            if (!knownSchema)
            {
                BackupStatusText.Text = Lang.T("导入失败: JSON 无效", "Import failed: invalid JSON");
                return;
            }

            // Back up whatever was the active config before switching to the chosen file.
            if (!sameFile && File.Exists(previousActive))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(previousActive)!);
                File.Copy(previousActive, previousActive + ".bak", overwrite: true);
            }

            // The chosen file becomes the active config: read from it now, and write back to it
            // on every future change (Apply / language switch); the choice persists across restarts.
            FrameSettings.SetConfigPath(sourcePath);
            FrameSettings loaded = FrameSettings.Load();
            OverlayManager.ApplySettings(loaded);
            Lang.Set(loaded.Language);
            ConfigPathText.Text = FrameSettings.ConfigPath;
            ConfigImported?.Invoke();
            BackupStatusText.Text = Lang.T("已导入并设为活动配置", "Imported and set as active config");
        }
        catch (Exception ex)
        {
            BackupStatusText.Text = string.Format(
                Lang.T("导入失败: {0}", "Import failed: {0}"), ex.Message);
        }
    }

    /// <summary>Case-insensitive root property lookup (legacy configs mix camelCase and PascalCase keys).</summary>
    private static bool HasRootProperty(JsonElement root, string name)
    {
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Title-bar drag: any press on the heading row moves the window.</summary>
    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>Opens the project repository (moved here from the border-settings dialog).</summary>
    private void GithubButton_Click(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo(
            "https://github.com/bushidiao/DesktopSpark") { UseShellExecute = true });

    // Same hero entrance as the settings dialog (expressive spatial spring + surface fade).
    private void PlayEntrance()
    {
        RootBorder.Opacity = 0;
        var scale = new System.Windows.Media.ScaleTransform(0.92, 0.92);
        RootBorder.RenderTransform = scale;

        var sb = new Storyboard();
        DoubleAnimation sx = new(0.92, 1, TimeSpan.FromMilliseconds(500)) { EasingFunction = M3Motion.SpatialStrong };
        Storyboard.SetTarget(sx, scale);
        Storyboard.SetTargetProperty(sx, new PropertyPath("ScaleX"));
        DoubleAnimation sy = new(0.92, 1, TimeSpan.FromMilliseconds(500)) { EasingFunction = M3Motion.SpatialStrong };
        Storyboard.SetTarget(sy, scale);
        Storyboard.SetTargetProperty(sy, new PropertyPath("ScaleY"));
        DoubleAnimation fade = new(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = M3Motion.Effects };
        Storyboard.SetTarget(fade, RootBorder);
        Storyboard.SetTargetProperty(fade, new PropertyPath("Opacity"));
        sb.Children.Add(sx);
        sb.Children.Add(sy);
        sb.Children.Add(fade);
        sb.Begin();
    }
}