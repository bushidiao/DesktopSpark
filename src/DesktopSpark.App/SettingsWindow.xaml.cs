using System.Globalization;
using System.Windows;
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

/// <summary>Maps slider value + track width to the active-track width (fraction * width).</summary>
public sealed class FractionWidthConverter : System.Windows.Data.IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4 || values[0] is not double v || values[1] is not double min
            || values[2] is not double max || values[3] is not double width)
        {
            return 0d;
        }

        double span = max - min;
        if (span <= 0 || width <= 0)
        {
            return 0d;
        }

        return Math.Clamp((v - min) / span, 0d, 1d) * width;
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => new object[0];
}

/// <summary>Left margin for the slider handle: fraction * track width - half the handle width.</summary>
public sealed class ThumbMarginConverter : System.Windows.Data.IMultiValueConverter
{
    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 4 || values[0] is not double v || values[1] is not double min
            || values[2] is not double max || values[3] is not double width)
        {
            return new Thickness(0);
        }

        double span = max - min;
        if (span <= 0 || width <= 0)
        {
            return new Thickness(0);
        }

        return new Thickness(Math.Clamp((v - min) / span, 0d, 1d) * width - 2d, 0, 0, 0);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        => new object[0];
}

/// <summary>Settings GUI (M3 Expressive): edits the live <see cref="FrameSettings"/> and pushes them to every overlay.</summary>
public partial class SettingsWindow : Window
{
    private readonly DispatcherTimer _snackbarHide = new() { Interval = TimeSpan.FromSeconds(3) };

    public SettingsWindow()
    {
        // Baseline scheme follows the Windows app-mode setting (light/dark), detected once on open.
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(IsLightTheme() ? "/Themes/M3Roles.Light.xaml" : "/Themes/M3Roles.Dark.xaml", UriKind.RelativeOrAbsolute),
        });

        InitializeComponent();
        LoadFromSettings();
        MonitorText.Text = string.Join(" | ", OverlayManager.OpenWindows.Select(w => w.Monitor.ToString()));
        UpdateSwatch();
        UpdateOpacityText();
        ColorBox.TextChanged += (_, _) => UpdateSwatch();
        OpacitySlider.ValueChanged += (_, _) => UpdateOpacityText();
        _snackbarHide.Tick += (_, _) => { _snackbarHide.Stop(); HideSnackbar(); };
        ClickThroughBox.Checked += (_, _) => AnimateSwitch(true);
        ClickThroughBox.Unchecked += (_, _) => AnimateSwitch(false);
        Loaded += (_, _) => PlayEntrance();
        // ContentRendered (not Loaded): template parts only exist after the first layout pass.
        ContentRendered += (_, _) => AnimateSwitch(ClickThroughBox.IsChecked == true, animate: false);
    }

    /// <summary>
    /// Switch handle morph (16dp off / 24dp on, spatial spring) and track color swap
    /// (effects spring). Built here instead of template BeginStoryboard triggers, which
    /// fail to seal when shared easings are referenced from XAML.
    /// </summary>
    private void AnimateSwitch(bool on, bool animate = true)
    {
        if (ClickThroughBox.FindName("Handle") is not System.Windows.Shapes.Ellipse handle
            || ClickThroughBox.FindName("Track") is not System.Windows.Controls.Border track)
        {
            return;
        }

        double size = on ? 24 : 16;
        Thickness margin = new(on ? 24 : 8, 0, 0, 0);
        System.Windows.Media.Color handleFill = (System.Windows.Media.Color)FindResource(on ? "M3.C.OnPrimary" : "M3.C.Outline");
        System.Windows.Media.Color trackBg = (System.Windows.Media.Color)FindResource(on ? "M3.C.Primary" : "M3.C.SC.Highest");
        System.Windows.Media.Color trackBorder = (System.Windows.Media.Color)FindResource(on ? "M3.C.Primary" : "M3.C.Outline");

        if (!animate)
        {
            handle.Width = size;
            handle.Height = size;
            handle.Margin = margin;
            handle.Fill = new SolidColorBrush(handleFill);
            track.Background = new SolidColorBrush(trackBg);
            track.BorderBrush = new SolidColorBrush(trackBorder);
            return;
        }

        var sb = new Storyboard();
        AddDouble(sb, handle, "Width", size);
        AddDouble(sb, handle, "Height", size);
        var ma = new ThicknessAnimation(margin, TimeSpan.FromMilliseconds(350)) { EasingFunction = M3Motion.Spatial };
        Storyboard.SetTarget(ma, handle);
        Storyboard.SetTargetProperty(ma, new PropertyPath("Margin"));
        sb.Children.Add(ma);
        AddColor(sb, handle, "Fill.Color", handleFill);
        AddColor(sb, track, "Background.Color", trackBg);
        AddColor(sb, track, "BorderBrush.Color", trackBorder);
        sb.Begin();
    }

    private static void AddDouble(Storyboard sb, DependencyObject target, string path, double to)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(350)) { EasingFunction = M3Motion.Spatial };
        Storyboard.SetTarget(a, target);
        Storyboard.SetTargetProperty(a, new PropertyPath(path));
        sb.Children.Add(a);
    }

    private static void AddColor(Storyboard sb, DependencyObject target, string path, System.Windows.Media.Color to)
    {
        var a = new ColorAnimation(to, TimeSpan.FromMilliseconds(200)) { EasingFunction = M3Motion.Effects };
        Storyboard.SetTarget(a, target);
        Storyboard.SetTargetProperty(a, new PropertyPath(path));
        sb.Children.Add(a);
    }

    private FrameSettings Settings => OverlayManager.Settings;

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

        s.CornerRadius = int.TryParse(RadiusBox.Text, out int r) ? Math.Max(0, r) : s.CornerRadius;
        if (!string.IsNullOrWhiteSpace(ColorBox.Text))
        {
            s.Color = ColorBox.Text.Trim();
        }

        s.Opacity = OpacitySlider.Value;
        s.ClickThrough = ClickThroughBox.IsChecked == true;

        OverlayManager.Refresh();
        ShowSnackbar("已应用");
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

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