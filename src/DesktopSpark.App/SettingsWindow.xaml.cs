using System.Globalization;
using System.Text;
using System.Windows;

namespace DesktopSpark.App;

/// <summary>Settings GUI: edits the live <see cref="FrameSettings"/> and pushes them to every overlay.</summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        LoadFromSettings();
        MonitorText.Text = string.Join(" | ", OverlayManager.OpenWindows.Select(w => w.Monitor.ToString()));
    }

    private FrameSettings Settings => OverlayManager.Settings;

    private void LoadFromSettings()
    {
        FrameSettings s = Settings;
        ThicknessBox.Text = s.Thickness.ToString(CultureInfo.InvariantCulture);
        RadiusBox.Text = s.CornerRadius.ToString(CultureInfo.InvariantCulture);
        ColorBox.Text = s.Color;
        OpacitySlider.Value = s.Opacity;
        FillBox.Text = s.Fill;
        FillOpacitySlider.Value = s.FillOpacity;
        ClickThroughBox.IsChecked = s.ClickThrough;
        StatusText.Text = "";
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        FrameSettings s = Settings;
        s.Thickness = int.TryParse(ThicknessBox.Text, out int t) ? Math.Max(1, t) : s.Thickness;
        s.CornerRadius = int.TryParse(RadiusBox.Text, out int r) ? Math.Max(0, r) : s.CornerRadius;
        if (!string.IsNullOrWhiteSpace(ColorBox.Text))
        {
            s.Color = ColorBox.Text.Trim();
        }

        s.Opacity = OpacitySlider.Value;
        if (!string.IsNullOrWhiteSpace(FillBox.Text))
        {
            s.Fill = FillBox.Text.Trim();
        }

        s.FillOpacity = FillOpacitySlider.Value;
        s.ClickThrough = ClickThroughBox.IsChecked == true;

        OverlayManager.Refresh();
        StatusText.Text = "已应用";
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
}