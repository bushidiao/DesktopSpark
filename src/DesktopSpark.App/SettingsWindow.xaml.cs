using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace DesktopSpark.App;

/// <summary>
/// Motion easing approximations of the M3 Expressive spring tokens. WPF has no spring
/// primitives, so the sanctioned cubic-bezier fallbacks are approximated:
/// spatial (moves/resizes, bounces) = BackEase overshoot; effects (color/opacity, never
/// overshoots) = CubicEase ease-out. Durations per the web conversion table
/// (expressive fast spatial 350ms, default spatial 500ms, default effects 200ms).
/// </summary>
public static class M3Motion
{
    public static BackEase Spatial { get; } = new() { EasingMode = EasingMode.EaseOut, Amplitude = 0.15 };
    public static BackEase SpatialStrong { get; } = new() { EasingMode = EasingMode.EaseOut, Amplitude = 0.2 };
    public static CubicEase Effects { get; } = new() { EasingMode = EasingMode.EaseOut };
}

/// <summary>Settings GUI (M3 Expressive via MDIX): edits the live <see cref="FrameSettings"/> and pushes them to every overlay.</summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        // Baseline scheme roles follow the Windows app-mode setting (light/dark), detected once
        // on open. Added after InitializeComponent: the generated code replaces Window.Resources,
        // so dictionaries merged before it would be discarded.
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(M3Theme.IsLightTheme() ? "/Themes/M3Roles.Light.xaml" : "/Themes/M3Roles.Dark.xaml", UriKind.RelativeOrAbsolute),
        });
        LoadFromSettings();
        MonitorText.Text = string.Join(" | ", OverlayManager.OpenWindows.Select(w => w.Monitor.ToString()));
        UpdateSwatch();
        UpdateOpacityText();
        UpdateColorFieldVisibility();
        ApplyLanguage();
        Lang.Changed += ApplyLanguage;
        ApplySampledTheme();
        ColorBox.TextChanged += (_, _) => UpdateSwatch();
        OpacitySlider.ValueChanged += (_, _) => UpdateOpacityText();
        UniformThicknessBox.Checked += (_, _) => UpdateThicknessMode();
        UniformThicknessBox.Unchecked += (_, _) => UpdateThicknessMode();
        AppThicknessBox.Checked += (_, _) => UpdateAppThicknessEditor();
        AppThicknessBox.Unchecked += (_, _) => UpdateAppThicknessEditor();
        WallpaperColorBox.Checked += (_, _) => UpdateColorFieldVisibility();
        WallpaperColorBox.Unchecked += (_, _) => UpdateColorFieldVisibility();
        _snackbarHide.Tick += (_, _) => { _snackbarHide.Stop(); HideSnackbar(); };
        Loaded += (_, _) => PlayEntrance();
    }

    /// <summary>Resampled when the window opens and again on Apply (the wallpaper may have changed).</summary>
    private void ApplySampledTheme() => M3Theme.Apply(this);

    /// <summary>
    /// Re-apply every user-facing string for the current <see cref="Lang"/>; called on open
    /// and on language switch (the combo in the app-settings dialog).
    /// </summary>
    private void ApplyLanguage()
    {
        UniformThicknessText.Text = Lang.T("统一边框厚度", "Uniform border thickness");
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ThicknessTopBox, Lang.T("上边框厚度 px", "Top thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ThicknessRightBox, Lang.T("右边框厚度 px", "Right thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ThicknessBottomBox, Lang.T("下边框厚度 px", "Bottom thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ThicknessLeftBox, Lang.T("左边框厚度 px", "Left thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(UniformThicknessValueBox, Lang.T("边框厚度 px", "Border thickness px"));
        AppThicknessText.Text = Lang.T("按应用区分边框厚度", "Per-app border thickness");
        DesktopThicknessText.Text = Lang.T("桌面", "Desktop");
        MaterialDesignThemes.Wpf.HintAssist.SetHint(DesktopThicknessBox, Lang.T("厚度 px", "Thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(AppAddThicknessBox, Lang.T("厚度 px", "Thickness px"));
        AppAddButton.Content = Lang.T("添加", "Add");
        RebuildAppRules(); // re-render rule rows (thickness hints + remove tooltips) with the new language
        MaterialDesignThemes.Wpf.HintAssist.SetHint(RadiusBox, Lang.T("圆角半径 px", "Corner radius px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ColorBox, Lang.T("边框颜色", "Border color"));
        WallpaperColorText.Text = Lang.T("壁纸取色", "Wallpaper color");
        OpacityText.Text = Lang.T("边框不透明度", "Border opacity");
        ClickThroughText.Text = Lang.T("点击穿透", "Click-through");
        AppSettingsButton.ToolTip = Lang.T("软件设置", "App settings");
        MinimizeButton.ToolTip = Lang.T("最小化", "Minimize");
        CloseButton.ToolTip = Lang.T("关闭", "Close");
        GithubButton.ToolTip = Lang.T("GitHub 仓库", "GitHub repo");
        TextCloseButton.Content = Lang.T("关闭", "Close");
        ApplyButton.Content = Lang.T("应用", "Apply");
    }

    private FrameSettings Settings => OverlayManager.Settings;

    private void LoadFromSettings()
    {
        FrameSettings s = Settings;
        ThicknessTopBox.Text = s.TopThickness.ToString(CultureInfo.InvariantCulture);
        ThicknessBottomBox.Text = s.BottomThickness.ToString(CultureInfo.InvariantCulture);
        ThicknessLeftBox.Text = s.LeftThickness.ToString(CultureInfo.InvariantCulture);
        ThicknessRightBox.Text = s.RightThickness.ToString(CultureInfo.InvariantCulture);
        RadiusBox.Text = s.CornerRadius.ToString(CultureInfo.InvariantCulture);
        ColorBox.Text = s.Color;
        OpacitySlider.Value = s.Opacity;
        ClickThroughBox.IsChecked = s.ClickThrough;
        UniformThicknessBox.IsChecked = s.UniformThickness;
        UniformThicknessValueBox.Text = s.Thickness.ToString(CultureInfo.InvariantCulture);
        UpdateThicknessMode();
        WallpaperColorBox.IsChecked = s.WallpaperColor;

        // Per-app thickness section: switch, desktop rule, rule rows; the exe picker lists
        // running window-owning apps (excluding this process) plus every existing rule key.
        AppThicknessBox.IsChecked = s.AppThicknessEnabled;
        DesktopThicknessBox.Text = s.DesktopThickness?.ToString(CultureInfo.InvariantCulture);
        _appRules.Clear();
        foreach (KeyValuePair<string, int> rule in s.AppThickness.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
        {
            _appRules.Add((rule.Key, rule.Value.ToString(CultureInfo.InvariantCulture)));
        }

        SortedSet<string> exes = new(StringComparer.OrdinalIgnoreCase);
        foreach (Process p in Process.GetProcesses())
        {
            try
            {
                if (p.Id != Environment.ProcessId && p.MainWindowHandle != IntPtr.Zero)
                {
                    exes.Add(p.ProcessName + ".exe");
                }
            }
            catch (Exception)
            {
                // process exited between enumeration and property access
            }
            finally
            {
                p.Dispose();
            }
        }

        foreach (string key in s.AppThickness.Keys)
        {
            exes.Add(key);
        }

        AppAddCombo.ItemsSource = exes.ToList();
        UpdateAppThicknessEditor();
        RebuildAppRules();
    }

    /// <summary>Uniform mode shows the single thickness field and collapses the per-side grid.</summary>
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

    private void AppSettingsButton_Click(object sender, RoutedEventArgs e) =>
        ((App)System.Windows.Application.Current).ShowAppSettings();

    /// <summary>
    /// While wallpaper sampling is on the hex color field is redundant (the border color
    /// follows the wallpaper average), so hide the whole field row (box + swatch).
    /// </summary>
    private void UpdateColorFieldVisibility() =>
        ColorFieldGrid.Visibility = WallpaperColorBox.IsChecked == true
            ? Visibility.Collapsed
            : Visibility.Visible;

    private void UpdateThicknessMode()
    {
        bool uniform = UniformThicknessBox.IsChecked == true;
        ThicknessGridTop.Visibility = uniform ? Visibility.Collapsed : Visibility.Visible;
        ThicknessGridBottom.Visibility = uniform ? Visibility.Collapsed : Visibility.Visible;
        UniformThicknessValueBox.Visibility = uniform ? Visibility.Visible : Visibility.Collapsed;
    }

    // Per-app thickness rule rows (exe name + thickness text); rebuilt into AppRulesPanel.
    private readonly List<(string Exe, string Thickness)> _appRules = new();

    /// <summary>Per-app section: the editor shows only while the switch is on.</summary>
    private void UpdateAppThicknessEditor() =>
        AppThicknessEditor.Visibility = AppThicknessBox.IsChecked == true
            ? Visibility.Visible
            : Visibility.Collapsed;

    /// <summary>
    /// Rebuilds the rule rows in <see cref="AppRulesPanel"/> from <see cref="_appRules"/>:
    /// exe name (12px on-surface-variant, ellipsized) + thickness field + remove icon
    /// button, 8dp row spacing. Each thickness field writes its text back into the model
    /// so Apply persists in-row edits.
    /// </summary>
    private void RebuildAppRules()
    {
        AppRulesPanel.Children.Clear();
        foreach ((string exe, string thickness) in _appRules)
        {
            Grid row = new() { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock name = new()
            {
                Text = exe,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 8, 0),
            };
            name.SetResourceReference(TextBlock.ForegroundProperty, "M3.OnSurfaceVariant");
            Grid.SetColumn(name, 0);
            row.Children.Add(name);

            System.Windows.Controls.TextBox thicknessBox = new()
            {
                Width = 72,
                Text = thickness,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                Style = (Style)FindResource("M3EOutlinedTextBox"),
            };
            MaterialDesignThemes.Wpf.HintAssist.SetHint(thicknessBox, Lang.T("厚度 px", "Thickness px"));
            thicknessBox.SetResourceReference(MaterialDesignThemes.Wpf.HintAssist.HintPaddingBrushProperty, "M3.SC.High");
            thicknessBox.TextChanged += (_, _) =>
            {
                // keep the model in sync with in-row edits so Apply persists them
                for (int i = 0; i < _appRules.Count; i++)
                {
                    if (string.Equals(_appRules[i].Exe, exe, StringComparison.OrdinalIgnoreCase))
                    {
                        _appRules[i] = (exe, thicknessBox.Text);
                    }
                }
            };
            Grid.SetColumn(thicknessBox, 1);
            row.Children.Add(thicknessBox);

            System.Windows.Controls.Button remove = new()
            {
                Style = (Style)FindResource("M3EIconRound"),
                Padding = new Thickness(0),
                ToolTip = Lang.T("移除", "Remove"),
            };
            Path closeIcon = new()
            {
                Width = 20,
                Height = 20,
                Stretch = Stretch.None,
                StrokeThickness = 2,
                Data = Geometry.Parse("M 5,5 L 15,15 M 15,5 L 5,15"),
            };
            // same pattern as the title-bar icon buttons: the stroke follows the button foreground
            closeIcon.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding
            {
                RelativeSource = new System.Windows.Data.RelativeSource { AncestorType = typeof(ButtonBase) },
                Path = new System.Windows.PropertyPath("Foreground"),
            });
            remove.Content = closeIcon;
            remove.Click += (_, _) =>
            {
                _appRules.RemoveAll(r => string.Equals(r.Exe, exe, StringComparison.OrdinalIgnoreCase));
                RebuildAppRules();
            };
            Grid.SetColumn(remove, 2);
            row.Children.Add(remove);

            AppRulesPanel.Children.Add(row);
        }
    }

    private void UpdateSwatch()
    {
        try
        {
            if (System.Windows.Media.ColorConverter.ConvertFromString(ColorBox.Text.Trim()) is System.Windows.Media.Color c)
            {
                Swatch.Fill = new SolidColorBrush(c);
            }
        }
        catch (FormatException)
        {
            // keep the previous swatch while the text is not a valid color
        }
    }

    private void UpdateOpacityText()
    {
        OpacityValueText.Text = $"{(int)Math.Round(OpacitySlider.Value * 100)}%";
    }

    /// <summary>
    /// Adds a per-app thickness rule from the add row (selected exe + thickness); an
    /// existing exe is overwritten. Requires a non-negative integer thickness.
    /// </summary>
    private void AppAddButton_Click(object sender, RoutedEventArgs e)
    {
        if (AppAddCombo.SelectedItem is not string exe || string.IsNullOrWhiteSpace(exe))
        {
            return;
        }

        if (!int.TryParse(AppAddThicknessBox.Text, out int thickness) || thickness < 0)
        {
            return;
        }

        string text = thickness.ToString(CultureInfo.InvariantCulture);
        int existing = _appRules.FindIndex(r => string.Equals(r.Exe, exe, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            _appRules[existing] = (exe, text);
        }
        else
        {
            _appRules.Add((exe, text));
        }

        RebuildAppRules();
        AppAddCombo.SelectedItem = null;
        AppAddThicknessBox.Text = string.Empty;
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        FrameSettings s = Settings;
        if (int.TryParse(ThicknessTopBox.Text, out int top) && top >= 0)
        {
            s.ThicknessTop = top;
        }

        if (int.TryParse(ThicknessBottomBox.Text, out int bottom) && bottom >= 0)
        {
            s.ThicknessBottom = bottom;
        }

        if (int.TryParse(ThicknessLeftBox.Text, out int left) && left >= 0)
        {
            s.ThicknessLeft = left;
        }

        if (int.TryParse(ThicknessRightBox.Text, out int right) && right >= 0)
        {
            s.ThicknessRight = right;
        }

        // Uniform mode: one value drives every side; per-side overrides are cleared.
        s.UniformThickness = UniformThicknessBox.IsChecked == true;
        if (s.UniformThickness)
        {
            if (int.TryParse(UniformThicknessValueBox.Text, out int uniform) && uniform >= 0)
            {
                s.Thickness = uniform;
            }

            s.ThicknessTop = s.ThicknessRight = s.ThicknessBottom = s.ThicknessLeft = null;
        }

        s.WallpaperColor = WallpaperColorBox.IsChecked == true;
        s.CornerRadius = int.TryParse(RadiusBox.Text, out int r) ? Math.Max(0, r) : s.CornerRadius;
        if (!string.IsNullOrWhiteSpace(ColorBox.Text))
        {
            s.Color = ColorBox.Text.Trim();
        }

        s.Opacity = OpacitySlider.Value;
        s.ClickThrough = ClickThroughBox.IsChecked == true;

        // Per-app thickness rules; also closes the pre-existing gap where Apply never
        // persisted anything to disk.
        s.AppThicknessEnabled = AppThicknessBox.IsChecked == true;
        s.DesktopThickness = int.TryParse(DesktopThicknessBox.Text, out int dt) && dt >= 0 ? dt : null;
        s.AppThickness = _appRules
            .Where(r => int.TryParse(r.Thickness, out _))
            .ToDictionary(r => r.Exe.ToLowerInvariant(), r => int.Parse(r.Thickness, CultureInfo.InvariantCulture));
        s.Save(FrameSettings.ConfigPath);

        OverlayManager.Refresh();
        ApplySampledTheme(); // the wallpaper may have changed since the window opened
        ShowSnackbar("已应用");
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void GithubButton_Click(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "https://github.com/bushidiao/DesktopSpark") { UseShellExecute = true });

    // Hero moment (the one on this screen): dialog enters with an expressive spatial
    // spring (default spatial 500ms, overshoot) while the surface fades in (effects).
    private void PlayEntrance()
    {
        RootBorder.Opacity = 0;
        var scale = new ScaleTransform(0.92, 0.92);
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

    // Snackbar confirmation: rise with the spatial spring (350ms) while fading in (effects
    // 200ms); auto-hide after 3s with the effects ease.
    private readonly DispatcherTimer _snackbarHide = new() { Interval = TimeSpan.FromSeconds(3) };

    private void ShowSnackbar(string message)
    {
        SnackbarText.Text = message;
        Snackbar.BeginAnimation(OpacityProperty, null);
        SnackbarShift.BeginAnimation(TranslateTransform.YProperty, null);

        var sb = new Storyboard();
        DoubleAnimation fade = new(0, 1, TimeSpan.FromMilliseconds(200)) { EasingFunction = M3Motion.Effects };
        Storyboard.SetTarget(fade, Snackbar);
        Storyboard.SetTargetProperty(fade, new PropertyPath("Opacity"));
        DoubleAnimation rise = new(56, 0, TimeSpan.FromMilliseconds(350)) { EasingFunction = M3Motion.Spatial };
        Storyboard.SetTarget(rise, SnackbarShift);
        Storyboard.SetTargetProperty(rise, new PropertyPath("Y"));
        sb.Children.Add(fade);
        sb.Children.Add(rise);
        sb.Begin();
        _snackbarHide.Start();
    }

    private void HideSnackbar()
    {
        var sb = new Storyboard();
        DoubleAnimation fade = new(Snackbar.Opacity, 0, TimeSpan.FromMilliseconds(200)) { EasingFunction = M3Motion.Effects };
        Storyboard.SetTarget(fade, Snackbar);
        Storyboard.SetTargetProperty(fade, new PropertyPath("Opacity"));
        DoubleAnimation drop = new(0, 56, TimeSpan.FromMilliseconds(200)) { EasingFunction = M3Motion.Effects };
        Storyboard.SetTarget(drop, SnackbarShift);
        Storyboard.SetTargetProperty(drop, new PropertyPath("Y"));
        sb.Children.Add(fade);
        sb.Children.Add(drop);
        sb.Begin();
    }
}
