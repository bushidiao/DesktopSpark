using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DesktopSpark.Widgets;

namespace Widgets.AudioViz;

/// <summary>
/// Live audio spectrum visualizer: captures the system mix via WASAPI loopback
/// (zero external dependencies) and draws one bar per frequency band along the edge.
/// </summary>
public sealed class AudioVizWidget : ISparkWidget
{
    public string Id => "audio-viz";
    public string DisplayName => "Audio Spectrum";

    // Wide thin strip on horizontal edges, tall thin strip on vertical edges.
    public double PreferredAspect => 6.0;

    public IReadOnlyList<WidgetSetting> Settings { get; } = new[]
    {
        new WidgetSetting { Key = "barCount", Label = "条数 (8-64)", Kind = WidgetSettingKind.Integer, DefaultValue = "24" },
        new WidgetSetting { Key = "smoothing", Label = "平滑 (0-95%)", Kind = WidgetSettingKind.Integer, DefaultValue = "70" },
        new WidgetSetting { Key = "style", Label = "样式", Kind = WidgetSettingKind.Choice, DefaultValue = "底部对齐", Choices = new[] { "底部对齐", "居中对齐" } },
        new WidgetSetting { Key = "gain", Label = "灵敏度(0.5-4.0)", Kind = WidgetSettingKind.Text, DefaultValue = "1.5" },
        new WidgetSetting { Key = "color", Label = "频谱颜色(#RRGGBB,空=自动)", Kind = WidgetSettingKind.Text, DefaultValue = "" },
    };

    public FrameworkElement CreateView(WidgetContext context)
    {
        bool horizontal = context.Edge is "top" or "bottom";
        int barCount = ClampInt(context.GetSetting("barCount", "24"), 8, 64, 24);
        double smoothing = ClampInt(context.GetSetting("smoothing", "70"), 0, 95, 70) / 100.0;
        // 底部对齐 roots the bars at the band's outer edge (the look horizontal edges used);
        // 居中对齐 centres them across the band thickness (the look vertical edges used).
        bool centered = string.Equals(context.GetSetting("style", "底部对齐"), "居中对齐", StringComparison.Ordinal);
        double gain = double.TryParse(context.GetSetting("gain", "1.5"), out double g) ? Math.Clamp(g, 0.5, 4.0) : 1.5;

        // Custom colour when the setting parses, else the band's high-contrast foreground.
        string customColor = context.GetSetting("color", "");
        Brush barBrush = ResolveBrush(customColor, context.Environment.ForegroundColor);

        var root = new Grid { Background = Brushes.Transparent };
        var bars = new Rectangle[barCount];
        var panel = new StackPanel
        {
            Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        root.Children.Add(panel);

        double gap = Math.Max(1.0, Math.Min(4.0, (horizontal ? 160.0 : 60.0) / barCount));
        for (int i = 0; i < barCount; i++)
        {
            var rect = new Rectangle
            {
                Fill = barBrush,
                RadiusX = 1.5,
                RadiusY = 1.5,
                Margin = new Thickness(horizontal ? gap / 2 : 0, horizontal ? 0 : gap / 2, horizontal ? gap / 2 : 0, 0),
                // 底部对齐 roots the bars at the screen-edge side of the host rect (top edge on
                // the top border, bottom edge on the bottom border, etc.), tips growing toward
                // the band; 居中对齐 centres them across the band thickness. Per-edge direction
                // is derived from the actual edge, never hard-coded.
                VerticalAlignment = horizontal
                    ? (centered ? VerticalAlignment.Center : (context.Edge == "top" ? VerticalAlignment.Top : VerticalAlignment.Bottom))
                    : VerticalAlignment.Top,
                HorizontalAlignment = horizontal
                    ? HorizontalAlignment.Stretch
                    : (centered
                        ? HorizontalAlignment.Center
                        : (context.Edge == "left" ? HorizontalAlignment.Left : HorizontalAlignment.Right)),
            };
            bars[i] = rect;
            panel.Children.Add(rect);
        }

        var smoothed = new double[barCount];
        byte[] buffer = new byte[16384];
        WasapiLoopback? capture = null;
        try
        {
            capture = WasapiLoopback.Start();
        }
        catch (Exception)
        {
            // No default render device or activation failed: show a static idle strip.
            foreach (Rectangle rect in bars)
            {
                rect.Opacity = 0.35;
            }

            return root;
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) =>
        {
            int bytes;
            try
            {
                bytes = capture!.Read(buffer, buffer.Length);
            }
            catch (Exception)
            {
                return;
            }

            if (bytes <= 0)
            {
                return;
            }

            // Downmix to mono samples (float32 mix format is the Windows default).
            int sampleBytes = capture.BitsPerSample / 8;
            int channels = Math.Max(1, capture.Channels);
            int frameBytes = sampleBytes * channels;
            int frames = bytes / frameBytes;
            if (frames < barCount)
            {
                return;
            }

            int perBar = frames / barCount;
            for (int b = 0; b < barCount; b++)
            {
                double sum = 0;
                int start = b * perBar;
                for (int f = start; f < start + perBar; f++)
                {
                    int offset = f * frameBytes;
                    double acc = 0;
                    for (int c = 0; c < channels; c++)
                    {
                        // 3 = plain IEEE float, 65534 = WAVE_FORMAT_EXTENSIBLE (SubFormat tells
                        // the real layout; with 32-bit samples assume float, the shared default).
                        bool isFloat = sampleBytes == 4 &&
                            (capture.FormatTag == 3 || capture.FormatTag == 65534);
                        acc += isFloat
                            ? BitConverter.ToSingle(buffer, offset + c * sampleBytes)
                            : BitConverter.ToInt16(buffer, offset + c * sampleBytes) / 32768.0;
                    }

                    double mono = acc / channels;
                    sum += mono * mono;
                }

                double rms = Math.Sqrt(sum / perBar) * gain;
                double level = Math.Clamp(Math.Sqrt(rms), 0.0, 1.0);
                smoothed[b] = smoothed[b] * smoothing + level * (1.0 - smoothing);
            }

            // Map levels to bar sizes along the thickness axis.
            double available = horizontal ? root.ActualHeight : root.ActualWidth;
            if (available < 2)
            {
                return;
            }

            // A Rectangle in a StackPanel has zero desired size on the panel's flow axis, so
            // the cross-axis size must be set explicitly or nothing renders.
            double span = horizontal ? root.ActualWidth : root.ActualHeight;
            double barCross = Math.Max(1.0, (span - gap * barCount) / barCount);

            for (int b = 0; b < barCount; b++)
            {
                double size = Math.Max(2.0, smoothed[b] * available);
                if (horizontal)
                {
                    bars[b].Height = size;
                    bars[b].Width = barCross;
                }
                else
                {
                    bars[b].Width = size;
                    bars[b].Height = barCross;
                }
            }

        };

        root.Loaded += (_, _) => timer.Start();
        root.Unloaded += (_, _) =>
        {
            timer.Stop();
            capture!.Dispose();
        };
        context.EnvironmentChanged += () =>
        {
            barBrush = ResolveBrush(customColor, context.Environment.ForegroundColor);
            foreach (Rectangle rect in bars)
            {
                rect.Fill = barBrush;
            }
        };

        return root;
    }

    /// <summary>Parses a #RRGGBB/#AARRGGBB custom colour; blank or invalid falls back to the band foreground.</summary>
    private static Brush ResolveBrush(string custom, Color fallback)
    {
        Color color = fallback;
        if (!string.IsNullOrWhiteSpace(custom))
        {
            try
            {
                if (ColorConverter.ConvertFromString(custom) is Color parsed)
                {
                    color = parsed;
                }
            }
            catch (FormatException)
            {
                // keep the fallback
            }
        }

        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static int ClampInt(string text, int min, int max, int fallback)
    {
        return int.TryParse(text, out int value) ? Math.Clamp(value, min, max) : fallback;
    }

}