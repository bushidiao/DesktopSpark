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
        VersionText.Text =
            System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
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
        VersionLabel.Text = Lang.T("版本", "Version");
        ConfigLabel.Text = Lang.T("配置文件", "Config file");
        MinimizeButton.ToolTip = Lang.T("最小化", "Minimize");
        CloseButton.ToolTip = Lang.T("关闭", "Close");
        CloseContentButton.Content = Lang.T("关闭", "Close");
    }

    /// <summary>Title-bar drag: any press on the heading row moves the window.</summary>
    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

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