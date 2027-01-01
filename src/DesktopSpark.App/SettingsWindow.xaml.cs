using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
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
            Source = new Uri(IsLightTheme() ? "/Themes/M3Roles.Light.xaml" : "/Themes/M3Roles.Dark.xaml", UriKind.RelativeOrAbsolute),
        });
        LoadFromSettings();
        MonitorText.Text = string.Join(" | ", OverlayManager.OpenWindows.Select(w => w.Monitor.ToString()));
        UpdateSwatch();
        UpdateOpacityText();
        ApplySampledTheme();
        ColorBox.TextChanged += (_, _) => UpdateSwatch();
        OpacitySlider.ValueChanged += (_, _) => UpdateOpacityText();
        UniformThicknessBox.Checked += (_, _) => UpdateThicknessMode();
        UniformThicknessBox.Unchecked += (_, _) => UpdateThicknessMode();
        _snackbarHide.Tick += (_, _) => { _snackbarHide.Stop(); HideSnackbar(); };
        Loaded += (_, _) => PlayEntrance();
    }

    /// <summary>Window-level overrides of the primary M3 roles, replaced on every resample.</summary>
    private ResourceDictionary? _themeOverrides;

    /// <summary>
    /// Dynamic theme: derives the M3 primary roles (and the MDIX control palette via
    /// CustomColorTheme) from the sampled wallpaper average colour, so the GUI follows the
    /// desktop. Resampled when the window opens and again on Apply. CustomColorTheme is not
    /// reachable by x:Name (elements inside MergedDictionaries get no window field), so it is
    /// located by walking the merged dictionaries; its setters rebuild the tonal palettes.
    /// </summary>
    private void ApplySampledTheme()
    {
        string? seed = OverlayWindow.SampleWallpaperAverageColor();
        if (seed is null || System.Windows.Media.ColorConverter.ConvertFromString(seed) is not System.Windows.Media.Color c)
        {
            return; // keep the baseline scheme when no wallpaper resolves
        }

        bool light = IsLightTheme();
        MaterialDesignThemes.Wpf.CustomColorTheme? colorTheme = FindColorTheme();
        if (colorTheme is not null)
        {
            colorTheme.BaseTheme = light
                ? MaterialDesignThemes.Wpf.BaseTheme.Light
                : MaterialDesignThemes.Wpf.BaseTheme.Dark;
            colorTheme.PrimaryColor = c;
            var (h, s, l) = ToHsl(c);
            colorTheme.SecondaryColor = FromHsl((h + 30) % 360, s, l);
        }

        var onPrimary = Luminance(c) > 0.55
            ? System.Windows.Media.Colors.Black
            : System.Windows.Media.Colors.White;
        var container = light
            ? TowardColor(c, System.Windows.Media.Colors.White, 0.88)
            : TowardColor(c, System.Windows.Media.Colors.Black, 0.75);
        var onContainer = light
            ? TowardColor(c, System.Windows.Media.Colors.Black, 0.85)
            : TowardColor(c, System.Windows.Media.Colors.White, 0.88);

        // Material You: the surface ladder carries a low-chroma tint of the sampled
        // primary hue (same hue, low saturation, dark-theme lightness ladder); on-surface
        // roles stay baseline so text contrast is preserved.
        var (seedH, _, _) = ToHsl(c);
        System.Windows.Media.Color SurfaceTone(double lightness, double saturation)
            => FromHsl(seedH, saturation, lightness);

        _themeOverrides ??= new ResourceDictionary();
        _themeOverrides.Clear();
        _themeOverrides["M3.Primary"] = new SolidColorBrush(c);
        _themeOverrides["M3.OnPrimary"] = new SolidColorBrush(onPrimary);
        _themeOverrides["M3.PrimaryContainer"] = new SolidColorBrush(container);
        _themeOverrides["M3.OnPrimaryContainer"] = new SolidColorBrush(onContainer);
        _themeOverrides["M3.Surface"] = new SolidColorBrush(SurfaceTone(light ? 0.98 : 0.11, light ? 0.14 : 0.10));
        _themeOverrides["M3.SC.Low"] = new SolidColorBrush(SurfaceTone(light ? 0.96 : 0.13, light ? 0.14 : 0.10));
        _themeOverrides["M3.SC.Container"] = new SolidColorBrush(SurfaceTone(light ? 0.94 : 0.15, light ? 0.15 : 0.11));
        _themeOverrides["M3.SC.High"] = new SolidColorBrush(SurfaceTone(light ? 0.92 : 0.18, light ? 0.15 : 0.12));
        _themeOverrides["M3.SC.Highest"] = new SolidColorBrush(SurfaceTone(light ? 0.90 : 0.22, light ? 0.16 : 0.12));
        Resources.MergedDictionaries.Add(_themeOverrides);
    }

    private MaterialDesignThemes.Wpf.CustomColorTheme? FindColorTheme()
    {
        // BAML flattening puts the CustomColorTheme directly in Window.Resources.MergedDictionaries
        // (the XAML's outer ResourceDictionary IS Window.Resources); also scan one level deeper.
        foreach (ResourceDictionary top in Resources.MergedDictionaries)
        {
            if (top is MaterialDesignThemes.Wpf.CustomColorTheme cct)
            {
                return cct;
            }
            foreach (ResourceDictionary inner in top.MergedDictionaries)
            {
                if (inner is MaterialDesignThemes.Wpf.CustomColorTheme cct2)
                {
                    return cct2;
                }
            }
        }
        return null;
    }

    private static (double H, double S, double L) ToHsl(System.Windows.Media.Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2.0;
        double h = 0, s = 0;
        if (max > min)
        {
            double d = max - min;
            s = l > 0.5 ? d / (2 - max - min) : d / (max + min);
            h = max == r ? (g - b) / d + (g < b ? 6 : 0)
                : max == g ? (b - r) / d + 2
                : (r - g) / d + 4;
            h *= 60;
        }
        return (h, s, l);
    }

    private static System.Windows.Media.Color FromHsl(double h, double s, double l)
    {
        double ch = (1 - Math.Abs(2 * l - 1)) * s;
        double x = ch * (1 - Math.Abs((h / 60) % 2 - 1));
        double m = l - ch / 2;
        (double r, double g, double b) = h switch
        {
            < 60 => (ch, x, 0.0),
            < 120 => (x, ch, 0.0),
            < 180 => (0.0, ch, x),
            < 240 => (0.0, x, ch),
            < 300 => (x, 0.0, ch),
            _ => (ch, 0.0, x),
        };
        return System.Windows.Media.Color.FromRgb(
            (byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private static System.Windows.Media.Color TowardColor(
        System.Windows.Media.Color c, System.Windows.Media.Color target, double t)
        => System.Windows.Media.Color.FromRgb(
            (byte)(c.R + (target.R - c.R) * t),
            (byte)(c.G + (target.G - c.G) * t),
            (byte)(c.B + (target.B - c.B) * t));

    private static double Luminance(System.Windows.Media.Color c)
        => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;

    private static bool IsLightTheme()
    {
        try
        {
            using Microsoft.Win32.RegistryKey? key =
                Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? value = key?.GetValue("AppsUseLightTheme");
            return value is null || value is int i && i != 0;
        }
        catch
        {
            return true;
        }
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
    }

    /// <summary>Uniform mode shows the single thickness field and collapses the per-side grid.</summary>
    private void UpdateThicknessMode()
    {
        bool uniform = UniformThicknessBox.IsChecked == true;
        ThicknessGridTop.Visibility = uniform ? Visibility.Collapsed : Visibility.Visible;
        ThicknessGridBottom.Visibility = uniform ? Visibility.Collapsed : Visibility.Visible;
        UniformThicknessValueBox.Visibility = uniform ? Visibility.Visible : Visibility.Collapsed;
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