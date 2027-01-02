using System;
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

/// <summary>Settings GUI (M3 Expressive via MDIX): edits the live <see cref="FrameSettings"/> profiles and pushes them to every overlay.</summary>
public partial class SettingsWindow : Window
{
    /// <summary>Slot key of the profile the fields currently edit: "default", "desktop", or a lowercase exe name.</summary>
    private string _selectedProfileKey = "default";

    /// <summary>Guards the profile combo against programmatic selection changes (rebuilds must not reload the fields).</summary>
    private bool _suppressProfileSelection;

    /// <summary>One profile selector entry: slot key + display text (language-aware) + the live profile reference.</summary>
    private sealed class ProfileOption
    {
        public ProfileOption(string key, string text, Profile profile)
        {
            Key = key;
            Text = text;
            Profile = profile;
        }

        public string Key { get; }
        public string Text { get; }
        public Profile Profile { get; }

        public override string ToString() => Text;
    }

    public SettingsWindow()
    {
        InitializeComponent();
        WindowFade.Attach(this);
        // Baseline scheme roles follow the Windows app-mode setting (light/dark), detected once
        // on open. Added after InitializeComponent: the generated code replaces Window.Resources,
        // so dictionaries merged before it would be discarded.
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(M3Theme.IsLightTheme() ? "/Themes/M3Roles.Light.xaml" : "/Themes/M3Roles.Dark.xaml", UriKind.RelativeOrAbsolute),
        });
        LoadFromSettings();
        MonitorText.Text = string.Join(" | ", OverlayManager.OpenWindows.Select(w => w.Monitor.ToString()));
        ApplyLanguage();
        Lang.Changed += ApplyLanguage;
        ApplySampledTheme();
        // Live preview: every field edit writes straight into the selected profile and redraws
        // the overlays, so the border shows the change without pressing the save button.
        ColorBox.TextChanged += (_, _) => { UpdateSwatch(); LiveApply(); };
        OpacitySlider.ValueChanged += (_, _) => { UpdateOpacityText(); LiveApply(); };
        UniformThicknessBox.Checked += (_, _) => { UpdateThicknessMode(); LiveApply(); };
        UniformThicknessBox.Unchecked += (_, _) => { UpdateThicknessMode(); LiveApply(); };
        UniformCornerBox.Checked += (_, _) => { UpdateCornerMode(); LiveApply(); };
        UniformCornerBox.Unchecked += (_, _) => { UpdateCornerMode(); LiveApply(); };
        ThicknessTopBox.TextChanged += (_, _) => LiveApply();
        ThicknessRightBox.TextChanged += (_, _) => LiveApply();
        ThicknessBottomBox.TextChanged += (_, _) => LiveApply();
        ThicknessLeftBox.TextChanged += (_, _) => LiveApply();
        UniformThicknessValueBox.TextChanged += (_, _) => LiveApply();
        UniformRadiusBox.TextChanged += (_, _) => LiveApply();
        CornerRadiusTopLeftBox.TextChanged += (_, _) => LiveApply();
        CornerRadiusTopRightBox.TextChanged += (_, _) => LiveApply();
        CornerRadiusBottomLeftBox.TextChanged += (_, _) => LiveApply();
        CornerRadiusBottomRightBox.TextChanged += (_, _) => LiveApply();
        ClickThroughBox.Checked += (_, _) => LiveApply();
        ClickThroughBox.Unchecked += (_, _) => LiveApply();
        WallpaperColorBox.Checked += (_, _) => { UpdateColorFieldVisibility(); LiveApply(); };
        WallpaperColorBox.Unchecked += (_, _) => { UpdateColorFieldVisibility(); LiveApply(); };
        ThicknessFollowBox.Checked += (_, _) => UpdateFollowUi();
        ThicknessFollowBox.Unchecked += (_, _) => UpdateFollowUi();
        CornerFollowBox.Checked += (_, _) => UpdateFollowUi();
        CornerFollowBox.Unchecked += (_, _) => UpdateFollowUi();
        ColorFollowBox.Checked += (_, _) => UpdateFollowUi();
        ColorFollowBox.Unchecked += (_, _) => UpdateFollowUi();
        WallpaperFollowBox.Checked += (_, _) => UpdateFollowUi();
        WallpaperFollowBox.Unchecked += (_, _) => UpdateFollowUi();
        OpacityFollowBox.Checked += (_, _) => UpdateFollowUi();
        OpacityFollowBox.Unchecked += (_, _) => UpdateFollowUi();
        ClickThroughFollowBox.Checked += (_, _) => UpdateFollowUi();
        ClickThroughFollowBox.Unchecked += (_, _) => UpdateFollowUi();
        WidgetsFollowBox.Checked += (_, _) => UpdateFollowUi();
        WidgetsFollowBox.Unchecked += (_, _) => UpdateFollowUi();
        WidgetAddButton.Click += WidgetAddButton_Click;
        WidgetImportButton.Click += WidgetImportButton_Click;
        WallpaperColorBox.Checked += (_, _) => UpdateColorFieldVisibility();
        WallpaperColorBox.Unchecked += (_, _) => UpdateColorFieldVisibility();
        ProfileCombo.SelectionChanged += ProfileCombo_SelectionChanged;
        _snackbarHide.Tick += (_, _) => { _snackbarHide.Stop(); HideSnackbar(); };
        Loaded += (_, _) => { SnapToPixelGrid(); PlayEntrance(); };
    }

    /// <summary>Resampled when the window opens and again on Apply (the wallpaper may have changed).</summary>
    private void ApplySampledTheme() => M3Theme.Apply(this);

    /// <summary>
    /// Re-apply every user-facing string for the current <see cref="Lang"/>; called on open
    /// and on language switch (the combo in the app-settings dialog). The profile combo is
    /// rebuilt so its option texts (默认/Default, 桌面/Desktop) follow the language; field
    /// reload is suppressed so unapplied edits survive the switch.
    /// </summary>
    private void ApplyLanguage()
    {
        ProfileLabel.Text = Lang.T("配置方案", "Profile");
        ProfileRemoveButton.ToolTip = Lang.T("删除方案", "Remove profile");
        ProfileAddButton.Content = Lang.T("添加方案", "Add profile");
        RebuildProfileCombo(); // re-render option texts with the new language, keep the current selection

        UniformThicknessText.Text = Lang.T("统一边框厚度", "Uniform border thickness");
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ThicknessTopBox, Lang.T("上边框厚度 px", "Top thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ThicknessRightBox, Lang.T("右边框厚度 px", "Right thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ThicknessBottomBox, Lang.T("下边框厚度 px", "Bottom thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ThicknessLeftBox, Lang.T("左边框厚度 px", "Left thickness px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(UniformThicknessValueBox, Lang.T("边框厚度 px", "Border thickness px"));
        UniformCornerText.Text = Lang.T("统一圆角半径", "Uniform corner radius");
        MaterialDesignThemes.Wpf.HintAssist.SetHint(UniformRadiusBox, Lang.T("圆角半径 px", "Corner radius px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(CornerRadiusTopLeftBox, Lang.T("左上圆角 px", "Top-left radius px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(CornerRadiusTopRightBox, Lang.T("右上圆角 px", "Top-right radius px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(CornerRadiusBottomLeftBox, Lang.T("左下圆角 px", "Bottom-left radius px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(CornerRadiusBottomRightBox, Lang.T("右下圆角 px", "Bottom-right radius px"));
        MaterialDesignThemes.Wpf.HintAssist.SetHint(ColorBox, Lang.T("边框颜色", "Border color"));
        WallpaperColorText.Text = Lang.T("壁纸取色", "Wallpaper color");
        OpacityText.Text = Lang.T("边框不透明度", "Border opacity");
        ClickThroughText.Text = Lang.T("点击穿透", "Click-through");
        AppSettingsButton.ToolTip = Lang.T("软件设置", "App settings");
        TextCloseButton.Content = Lang.T("关闭", "Close");
        ApplyButton.Content = Lang.T("保存", "Save");

        // Widgets group: header strings + a full row rebuild so the edge selectors, size
        // hints and follow-thickness labels re-render in the new language. RebuildWidgetRows
        // suppresses LiveApply internally; it never writes the model (values come from it).
        WidgetsText.Text = Lang.T("小组件", "Widgets");
        WidgetsFollowBox.ToolTip = Lang.T("跟随默认方案的组件列表", "Follow the default plan's widget list");
        WidgetAddButton.Content = Lang.T("添加小组件", "Add widget");
        WidgetImportButton.Content = Lang.T("导入组件…", "Import widget…");
        RebuildWidgetRows();
    }

    private FrameSettings Settings => OverlayManager.Settings;

    /// <summary>
    /// Fills the exe picker (running window-owning apps, excluding this process, plus every
    /// existing app-profile key), selects the default profile in the selector combo and
    /// loads its values into the fields below.
    /// </summary>
    private void LoadFromSettings()
    {
        FrameSettings s = Settings;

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

        foreach (string key in s.AppProfiles.Keys)
        {
            exes.Add(key);
        }

        ProfileAddCombo.ItemsSource = exes.ToList();

        // Open on the profile that currently drives the overlays for the focused window, so a
        // manual edit applies to what the user is actually seeing (an imported per-app/desktop
        // plan otherwise masks edits made to the default plan).
        _selectedProfileKey = ResolveCurrentSlotKey(s);
        RebuildProfileCombo();
        LoadProfileIntoFields(GetSelectedProfile());
    }

    /// <summary>
    /// The profile slot that <see cref="OverlayManager.FocusKey"/> resolves to right now
    /// ("desktop", a lowercase exe name, or "default"), matching <see cref="FrameSettings.ResolveProfile"/>.
    /// </summary>
    private static string ResolveCurrentSlotKey(FrameSettings s)
    {
        string? key = OverlayManager.FocusKey;
        if (!string.IsNullOrEmpty(key))
        {
            if (s.AppProfiles.ContainsKey(key))
            {
                return key;
            }

            if (string.Equals(key, FocusTracker.DesktopKey, StringComparison.OrdinalIgnoreCase) && s.DesktopProfile is not null)
            {
                return FocusTracker.DesktopKey;
            }
        }

        return "default";
    }

    /// <summary>
    /// Hot-reload after a config import from the app-settings dialog: re-reads
    /// config.json from disk, swaps it into the live settings (every overlay refreshes)
    /// and reloads the exe picker, the profile combo and the fields (default selected).
    /// </summary>
    public void ReloadFromConfig()
    {
        FrameSettings loaded = FrameSettings.Load();
        OverlayManager.ApplySettings(loaded);
        LoadFromSettings();
    }

    /// <summary>
    /// Rebuilds the profile selector items — default, desktop (only when a desktop profile
    /// exists), then the app profiles sorted by exe — and re-selects
    /// <see cref="_selectedProfileKey"/> when it still exists. Selection changes are
    /// suppressed so rebuilds (open, language switch, add/remove) never clobber field edits.
    /// </summary>
    private void RebuildProfileCombo()
    {
        FrameSettings s = Settings;
        // The desktop slot is always offered: when no desktop profile exists yet, selecting it
        // creates one (cloned from the default) so the fields below edit it immediately.
        List<ProfileOption> options = new()
        {
            new ProfileOption("default", Lang.T("默认", "Default"), s.DefaultProfile),
            new ProfileOption("desktop", Lang.T("桌面", "Desktop"), s.DesktopProfile ?? s.DefaultProfile),
        };
        foreach (KeyValuePair<string, Profile> rule in s.AppProfiles.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
        {
            options.Add(new ProfileOption(rule.Key, rule.Key, rule.Value));
        }

        _suppressProfileSelection = true;
        ProfileCombo.ItemsSource = options;
        ProfileOption? selected = options.FirstOrDefault(o =>
            string.Equals(o.Key, _selectedProfileKey, StringComparison.OrdinalIgnoreCase));
        ProfileCombo.SelectedItem = selected ?? options[0];
        _selectedProfileKey = (ProfileCombo.SelectedItem as ProfileOption)?.Key ?? "default";
        _suppressProfileSelection = false;

        // default and desktop slots are permanent; only per-app profiles can be removed
        ProfileRemoveButton.IsEnabled = IsRemovableKey(_selectedProfileKey);
    }

    /// <summary>Only per-app profiles are removable; the default and desktop slots persist.</summary>
    private static bool IsRemovableKey(string key) =>
        !string.Equals(key, "default", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(key, "desktop", StringComparison.OrdinalIgnoreCase);

    /// <summary>User picked a profile in the selector combo: track the slot and load its values into the fields.</summary>
    private void ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressProfileSelection)
        {
            return;
        }

        if (ProfileCombo.SelectedItem is ProfileOption option)
        {
            _selectedProfileKey = option.Key;

            // Selecting the desktop slot before a desktop profile exists creates one from the
            // default profile, so the fields edit a real profile rather than a phantom default.
            Profile target = option.Profile;
            if (string.Equals(option.Key, FocusTracker.DesktopKey, StringComparison.OrdinalIgnoreCase))
            {
                FrameSettings s = Settings;
                if (s.DesktopProfile is null)
                {
                    s.DesktopProfile = CloneProfile(s.DefaultProfile);
                }
                target = s.DesktopProfile;
            }

            LoadProfileIntoFields(target);
        }

        ProfileRemoveButton.IsEnabled = IsRemovableKey(_selectedProfileKey);
    }

    /// <summary>
    /// Writes one profile's values into the editor fields (and refreshes the derived UI state).
    /// <see cref="_loadingFields"/> suppresses the follow-checkbox round-trips while filling.
    /// </summary>
    private void LoadProfileIntoFields(Profile p)
    {
        _loadingFields = true;
        _suppressLiveApply = true;
        // Follow checkboxes first (their handlers are suppressed while loading), then the
        // fields whose writes WriteFieldsToProfile may SKIP under a follow flag: filling them
        // before the thickness/corner boxes means the intermediate LiveApply fires triggered
        // by the later fills already carry this profile's own color/opacity/click-through —
        // otherwise a previous profile's stale values leak in and stick (the follow-color
        // skip leaves B.Color holding A's color after a switch).
        ThicknessFollowBox.IsChecked = !p.FollowThickness;
        CornerFollowBox.IsChecked = !p.FollowCornerRadius;
        ColorFollowBox.IsChecked = !p.FollowColor;
        WallpaperFollowBox.IsChecked = !p.FollowWallpaperColor;
        OpacityFollowBox.IsChecked = !p.FollowOpacity;
        ClickThroughFollowBox.IsChecked = !p.FollowClickThrough;
        WidgetsFollowBox.IsChecked = !p.FollowWidgets;
        ColorBox.Text = p.Color;
        OpacitySlider.Value = p.Opacity;
        ClickThroughBox.IsChecked = p.ClickThrough;
        WallpaperColorBox.IsChecked = p.WallpaperColor;
        UniformThicknessBox.IsChecked = p.UniformThickness;
        UniformThicknessValueBox.Text = p.Thickness.ToString(CultureInfo.InvariantCulture);
        ThicknessTopBox.Text = p.TopThickness.ToString(CultureInfo.InvariantCulture);
        ThicknessBottomBox.Text = p.BottomThickness.ToString(CultureInfo.InvariantCulture);
        ThicknessLeftBox.Text = p.LeftThickness.ToString(CultureInfo.InvariantCulture);
        ThicknessRightBox.Text = p.RightThickness.ToString(CultureInfo.InvariantCulture);
        UniformCornerBox.IsChecked = p.UniformCorner;
        UniformRadiusBox.Text = p.CornerRadius.ToString(CultureInfo.InvariantCulture);
        CornerRadiusTopLeftBox.Text = p.CornerRadiusTopLeft?.ToString(CultureInfo.InvariantCulture) ?? "";
        CornerRadiusTopRightBox.Text = p.CornerRadiusTopRight?.ToString(CultureInfo.InvariantCulture) ?? "";
        CornerRadiusBottomRightBox.Text = p.CornerRadiusBottomRight?.ToString(CultureInfo.InvariantCulture) ?? "";
        CornerRadiusBottomLeftBox.Text = p.CornerRadiusBottomLeft?.ToString(CultureInfo.InvariantCulture) ?? "";
        _loadingFields = false;
        _suppressLiveApply = false;
        UpdateThicknessMode();
        UpdateCornerMode();
        UpdateFollowUi();
        UpdateColorFieldVisibility();
        UpdateSwatch();
        UpdateOpacityText();
        // A config reload can keep the same slot key and follow state (UpdateFollowUi would
        // skip the rebuild); force fresh rows so the displayed list matches the reloaded model.
        RebuildWidgetRows();
        // Sync the overlays with the freshly loaded profile (flags are fresh after UpdateFollowUi).
        LiveApply();
    }

    /// <summary>Guards the follow-checkbox events against the programmatic fills in UpdateFollowUi/LoadProfileIntoFields.</summary>
    private bool _loadingFields;

    /// <summary>Suppresses the intermediate LiveApply fires caused by programmatic field fills
    /// while loading a profile: without it, each box fill writes its not-yet-complete field set
    /// into the newly selected profile, letting the previous profile's stale values stick.</summary>
    private bool _suppressLiveApply;

    /// <summary>
    /// Non-default profiles get a per-option "follow default" checkbox before each group: when
    /// checked, the group's controls gray out and show the default plan's values (the overlay
    /// renders the same merge via <see cref="FrameSettings.EffectiveProfile"/>). The default
    /// profile collapses all six checkbox rows.
    /// </summary>
    private void UpdateFollowUi()
    {
        if (_loadingFields)
        {
            return;
        }

        FrameSettings s = Settings;
        bool isDefault = string.Equals(_selectedProfileKey, "default", StringComparison.OrdinalIgnoreCase);
        Profile p = GetSelectedProfile();
        Profile d = s.DefaultProfile;

        // With the follow checkboxes present, indent every group's sub-rows so they align
        // under the header column (checkbox gutter). Checkbox checked = own values;
        // unchecked = follow default (fields gray out and show the default plan's values).
        double indent = isDefault ? 0.0 : 32.0;
        ThicknessGridTop.Margin = new Thickness(indent, 16, 0, 0);
        ThicknessGridBottom.Margin = new Thickness(indent, 16, 0, 0);
        UniformThicknessValueBox.Margin = new Thickness(indent, 16, 0, 0);
        CornerRadiusGridTop.Margin = new Thickness(indent, 16, 0, 0);
        CornerRadiusGridBottom.Margin = new Thickness(indent, 16, 0, 0);
        UniformRadiusBox.Margin = new Thickness(indent, 16, 0, 0);
        OpacitySlider.Margin = new Thickness(indent, 8, 0, 0);

        // Compute all six follow flags first and sync them into the model immediately, so the
        // field write-backs below (and the LiveApply they trigger) render with fresh flags.
        bool followThickness = !isDefault && ThicknessFollowBox.IsChecked != true;
        bool followCorner = !isDefault && CornerFollowBox.IsChecked != true;
        bool followColor = !isDefault && ColorFollowBox.IsChecked != true;
        bool followWallpaper = !isDefault && WallpaperFollowBox.IsChecked != true;
        bool followOpacity = !isDefault && OpacityFollowBox.IsChecked != true;
        bool followClickThrough = !isDefault && ClickThroughFollowBox.IsChecked != true;
        if (!isDefault)
        {
            p.FollowThickness = followThickness;
            p.FollowCornerRadius = followCorner;
            p.FollowColor = followColor;
            p.FollowWallpaperColor = followWallpaper;
            p.FollowOpacity = followOpacity;
            p.FollowClickThrough = followClickThrough;
        }

        ThicknessFollowBox.Visibility = isDefault ? Visibility.Collapsed : Visibility.Visible;
        if (followThickness)
        {
            UniformThicknessBox.IsChecked = d.UniformThickness;
            UniformThicknessValueBox.Text = d.Thickness.ToString(CultureInfo.InvariantCulture);
            ThicknessTopBox.Text = d.TopThickness.ToString(CultureInfo.InvariantCulture);
            ThicknessBottomBox.Text = d.BottomThickness.ToString(CultureInfo.InvariantCulture);
            ThicknessLeftBox.Text = d.LeftThickness.ToString(CultureInfo.InvariantCulture);
            ThicknessRightBox.Text = d.RightThickness.ToString(CultureInfo.InvariantCulture);
            UpdateThicknessMode();
        }

        UniformThicknessBox.IsEnabled = !followThickness;
        UniformThicknessValueBox.IsEnabled = !followThickness;
        ThicknessTopBox.IsEnabled = !followThickness;
        ThicknessRightBox.IsEnabled = !followThickness;
        ThicknessBottomBox.IsEnabled = !followThickness;
        ThicknessLeftBox.IsEnabled = !followThickness;

        CornerFollowBox.Visibility = isDefault ? Visibility.Collapsed : Visibility.Visible;
        if (followCorner)
        {
            UniformCornerBox.IsChecked = d.UniformCorner;
            UniformRadiusBox.Text = d.CornerRadius.ToString(CultureInfo.InvariantCulture);
            CornerRadiusTopLeftBox.Text = d.CornerRadiusTopLeft?.ToString(CultureInfo.InvariantCulture) ?? "";
            CornerRadiusTopRightBox.Text = d.CornerRadiusTopRight?.ToString(CultureInfo.InvariantCulture) ?? "";
            CornerRadiusBottomRightBox.Text = d.CornerRadiusBottomRight?.ToString(CultureInfo.InvariantCulture) ?? "";
            CornerRadiusBottomLeftBox.Text = d.CornerRadiusBottomLeft?.ToString(CultureInfo.InvariantCulture) ?? "";
            UpdateCornerMode();
        }

        UniformCornerBox.IsEnabled = !followCorner;
        UniformRadiusBox.IsEnabled = !followCorner;
        CornerRadiusTopLeftBox.IsEnabled = !followCorner;
        CornerRadiusTopRightBox.IsEnabled = !followCorner;
        CornerRadiusBottomRightBox.IsEnabled = !followCorner;
        CornerRadiusBottomLeftBox.IsEnabled = !followCorner;

        ColorFollowBox.Visibility = isDefault ? Visibility.Collapsed : Visibility.Visible;
        if (followColor)
        {
            ColorBox.Text = d.Color;
        }

        ColorBox.IsEnabled = !followColor;

        WallpaperFollowBox.Visibility = isDefault ? Visibility.Collapsed : Visibility.Visible;
        if (followWallpaper)
        {
            WallpaperColorBox.IsChecked = d.WallpaperColor;
        }

        WallpaperColorBox.IsEnabled = !followWallpaper;

        OpacityFollowBox.Visibility = isDefault ? Visibility.Collapsed : Visibility.Visible;
        if (followOpacity)
        {
            OpacitySlider.Value = d.Opacity;
        }

        OpacitySlider.IsEnabled = !followOpacity;

        ClickThroughFollowBox.Visibility = isDefault ? Visibility.Collapsed : Visibility.Visible;
        if (followClickThrough)
        {
            ClickThroughBox.IsChecked = d.ClickThrough;
        }

        ClickThroughBox.IsEnabled = !followClickThrough;

        // Widgets group: checkbox checked = this plan's own list; unchecked (non-default only)
        // shows the default plan's list read-only. The default profile hides the checkbox and
        // always edits its own list. Rows rebuild only when the displayed source or the
        // read-only state actually changes (LoadProfileIntoFields forces a fresh rebuild).
        bool followWidgets = !isDefault && WidgetsFollowBox.IsChecked != true;
        if (!isDefault)
        {
            p.FollowWidgets = followWidgets;
        }

        WidgetsFollowBox.Visibility = isDefault ? Visibility.Collapsed : Visibility.Visible;
        WidgetRowsPanel.Margin = new Thickness(indent, 8, 0, 0);
        WidgetAddButton.IsEnabled = !followWidgets;

        if (_widgetRowsSourceKey != (followWidgets ? "default" : _selectedProfileKey) || _widgetRowsReadOnly != followWidgets)
        {
            RebuildWidgetRows();
        }

        if (!isDefault)
        {
            // Redraw once after the checkbox-driven field/toggle write-backs above.
            OverlayManager.Refresh();
        }
    }

    /// <summary>Uniform corner mode shows the single radius field and collapses the per-corner grids.</summary>
    private void UpdateCornerMode()
    {
        bool uniform = UniformCornerBox.IsChecked == true;
        CornerRadiusGridTop.Visibility = uniform ? Visibility.Collapsed : Visibility.Visible;
        CornerRadiusGridBottom.Visibility = uniform ? Visibility.Collapsed : Visibility.Visible;
        UniformRadiusBox.Visibility = uniform ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The profile slot the fields currently edit (falls back to the default profile).</summary>
    private Profile GetSelectedProfile()
    {
        FrameSettings s = Settings;
        if (string.Equals(_selectedProfileKey, "desktop", StringComparison.OrdinalIgnoreCase) && s.DesktopProfile is not null)
        {
            return s.DesktopProfile;
        }

        if (s.AppProfiles.TryGetValue(_selectedProfileKey, out Profile? appProfile))
        {
            return appProfile;
        }

        return s.DefaultProfile;
    }

    /// <summary>Field-by-field copy of a profile (shared with the follow-default merge).</summary>
    private static Profile CloneProfile(Profile source) => FrameSettings.Clone(source);

    /// <summary>Title-bar drag: any press on the heading row moves the window.</summary>
    private void TitleBar_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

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

    /// <summary>Uniform mode shows the single thickness field and collapses the per-side grid.</summary>
    private void UpdateThicknessMode()
    {
        bool uniform = UniformThicknessBox.IsChecked == true;
        ThicknessGridTop.Visibility = uniform ? Visibility.Collapsed : Visibility.Visible;
        ThicknessGridBottom.Visibility = uniform ? Visibility.Collapsed : Visibility.Visible;
        UniformThicknessValueBox.Visibility = uniform ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Adds an app profile cloned from the default profile under the selected running exe
    /// (lowercase key, overwriting any existing entry), then selects it so the fields below
    /// edit the new profile immediately.
    /// </summary>
    private void ProfileAddButton_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileAddCombo.SelectedItem is not string exe || string.IsNullOrWhiteSpace(exe))
        {
            return;
        }

        FrameSettings s = Settings;
        string key = exe.Trim().ToLowerInvariant();
        s.AppProfiles[key] = CloneProfile(s.DefaultProfile);
        _selectedProfileKey = key;
        RebuildProfileCombo();
        LoadProfileIntoFields(GetSelectedProfile());
        ProfileAddCombo.SelectedItem = null;
    }

    /// <summary>
    /// Deletes the selected profile: the desktop profile nulls out, an app profile is removed
    /// from AppProfiles; the selection falls back to the default profile and the fields reload.
    /// </summary>
    private void ProfileRemoveButton_Click(object sender, RoutedEventArgs e)
    {
        if (!IsRemovableKey(_selectedProfileKey))
        {
            return;
        }

        FrameSettings s = Settings;
        s.AppProfiles.Remove(_selectedProfileKey);

        _selectedProfileKey = "default";
        RebuildProfileCombo();
        LoadProfileIntoFields(s.DefaultProfile);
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

    /// <summary>Save button: persist the live-edited profile and confirm via snackbar.</summary>
    private void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        LiveApply();
        Settings.Save(FrameSettings.ConfigPath);
        ApplySampledTheme(); // the wallpaper may have changed since the window opened
        ShowSnackbar(Lang.T("已保存", "Saved"));
    }

    /// <summary>
    /// Live-preview pass: writes the editor fields into the selected profile and redraws every
    /// overlay on each field event, so the border shows edits without pressing save.
    /// </summary>
    private void LiveApply()
    {
        if (_suppressLiveApply)
        {
            return;
        }

        bool isDefault = string.Equals(_selectedProfileKey, "default", StringComparison.OrdinalIgnoreCase);
        WriteFieldsToProfile(GetSelectedProfile(), isDefault);
        OverlayManager.Refresh();
    }

    /// <summary>
    /// Writes the editor fields back into the currently selected profile slot (default /
    /// desktop / AppProfiles[exe]).
    /// </summary>
    private void WriteFieldsToProfile(Profile profile, bool isDefault)
    {
        // Follow-default flags (non-default profiles only), checkbox checked = own values:
        // an unchecked group is rendered from the default plan, so its fields below are
        // skipped on write.
        profile.FollowThickness = !isDefault && ThicknessFollowBox.IsChecked != true;
        profile.FollowCornerRadius = !isDefault && CornerFollowBox.IsChecked != true;
        profile.FollowColor = !isDefault && ColorFollowBox.IsChecked != true;
        profile.FollowWallpaperColor = !isDefault && WallpaperFollowBox.IsChecked != true;
        profile.FollowOpacity = !isDefault && OpacityFollowBox.IsChecked != true;
        profile.FollowClickThrough = !isDefault && ClickThroughFollowBox.IsChecked != true;
        profile.FollowWidgets = !isDefault && WidgetsFollowBox.IsChecked != true;

        if (!profile.FollowThickness)
        {
            if (int.TryParse(ThicknessTopBox.Text, out int top) && top >= 0)
            {
                profile.ThicknessTop = top;
            }

            if (int.TryParse(ThicknessBottomBox.Text, out int bottom) && bottom >= 0)
            {
                profile.ThicknessBottom = bottom;
            }

            if (int.TryParse(ThicknessLeftBox.Text, out int left) && left >= 0)
            {
                profile.ThicknessLeft = left;
            }

            if (int.TryParse(ThicknessRightBox.Text, out int right) && right >= 0)
            {
                profile.ThicknessRight = right;
            }

            // Uniform mode: one value drives every side; per-side overrides are cleared.
            profile.UniformThickness = UniformThicknessBox.IsChecked == true;
            if (profile.UniformThickness)
            {
                if (int.TryParse(UniformThicknessValueBox.Text, out int uniform) && uniform >= 0)
                {
                    profile.Thickness = uniform;
                }

                profile.ThicknessTop = profile.ThicknessRight = profile.ThicknessBottom = profile.ThicknessLeft = null;
            }
        }

        if (!profile.FollowCornerRadius)
        {
            profile.UniformCorner = UniformCornerBox.IsChecked == true;
            if (profile.UniformCorner)
            {
                if (int.TryParse(UniformRadiusBox.Text, out int ur) && ur >= 0)
                {
                    profile.CornerRadius = ur;
                }

                profile.CornerRadiusTopLeft = profile.CornerRadiusTopRight =
                    profile.CornerRadiusBottomRight = profile.CornerRadiusBottomLeft = null;
            }
            else
            {
                // Empty corner boxes stay null: the corner falls back to profile.CornerRadius.
                profile.CornerRadiusTopLeft = ParseOptional(CornerRadiusTopLeftBox);
                profile.CornerRadiusTopRight = ParseOptional(CornerRadiusTopRightBox);
                profile.CornerRadiusBottomRight = ParseOptional(CornerRadiusBottomRightBox);
                profile.CornerRadiusBottomLeft = ParseOptional(CornerRadiusBottomLeftBox);
            }
        }

        if (!profile.FollowColor && !string.IsNullOrWhiteSpace(ColorBox.Text))
        {
            profile.Color = ColorBox.Text.Trim();
        }

        if (!profile.FollowWallpaperColor)
        {
            profile.WallpaperColor = WallpaperColorBox.IsChecked == true;
        }

        if (!profile.FollowOpacity)
        {
            profile.Opacity = OpacitySlider.Value;
        }

        if (!profile.FollowClickThrough)
        {
            profile.ClickThrough = ClickThroughBox.IsChecked == true;
        }
    }

    /// <summary>Parses an optional non-negative integer field; null when empty or invalid (the corner then follows <c>cornerRadius</c>).</summary>
    private static int? ParseOptional(System.Windows.Controls.TextBox box) =>
        int.TryParse(box.Text, out int v) && v >= 0 ? v : null;

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        // Close undoes every unsaved live edit: reload the last persisted config and push it
        // back to the overlays, discarding everything done since the last save.
        FrameSettings loaded = FrameSettings.Load();
        OverlayManager.ApplySettings(loaded);
        Close();
    }

    // Hero moment (the one on this screen): dialog enters with an expressive spatial
    // spring (default spatial 500ms, overshoot) while the surface fades in (effects).
    /// <summary>Snap the window origin to whole physical pixels. CenterScreen can land on
    /// fractional DIPs at non-100% scale (e.g. 125%), and a layered window sitting on a
    /// half-pixel boundary renders its ClearType text slightly fuzzy; rounding the origin to
    /// the device-pixel grid keeps glyph edges crisp.</summary>
    private void SnapToPixelGrid()
    {
        CompositionTarget? target = PresentationSource.FromVisual(this)?.CompositionTarget;
        if (target == null)
        {
            return;
        }
        double scale = target.TransformToDevice.M11;
        Left = Math.Round(Left * scale) / scale;
        Top = Math.Round(Top * scale) / scale;
    }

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