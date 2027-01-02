using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DesktopSpark.Widgets;

namespace Widgets.Clock;

/// <summary>
/// Sample widget: current time as one line of text, scaled to the border band.
/// Left-click copies the displayed time to the clipboard.
/// </summary>
public sealed class ClockWidget : ISparkWidget
{
    private const string DefaultFormat = "HH:mm:ss";

    public string Id => "clock";

    public string DisplayName => "Clock";

    public double PreferredAspect => 3.2;

    public IReadOnlyList<WidgetSetting> Settings { get; } = new[]
    {
        new WidgetSetting
        {
            Key = "format",
            Label = "时间格式",
            Kind = WidgetSettingKind.Text,
            DefaultValue = DefaultFormat,
        },
    };

    public FrameworkElement CreateView(WidgetContext context)
    {
        var brush = new SolidColorBrush(context.Environment.ForegroundColor);
        string format = ResolveFormat(context.GetSetting("format", DefaultFormat));

        var text = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontWeight = FontWeights.SemiBold,
            FontSize = 40,
            Text = DateTime.Now.ToString(format),
            Foreground = brush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var root = new Border
        {
            Background = Brushes.Transparent, // whole band rectangle is clickable
            Cursor = Cursors.Hand,
            ToolTip = "点击复制时间 / Click to copy time",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = text,
            },
        };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
        bool started = false;

        void Tick(object? sender, EventArgs e)
        {
            // Re-align to the next whole-second boundary so ticks never drift or pile up.
            DateTime now = DateTime.Now;
            timer.Interval = TimeSpan.FromMilliseconds(1000 - now.Millisecond);
            text.Text = DateTime.Now.ToString(format);
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (started)
            {
                return; // defensive: loaded twice without unload
            }

            started = true;
            context.EnvironmentChanged += OnEnvironmentChanged;
            root.MouseLeftButtonUp += OnClicked;
            timer.Tick += Tick;
            Tick(null, EventArgs.Empty); // paint immediately, then schedule to the second boundary
            timer.Start();
        }

        void OnUnloaded(object sender, RoutedEventArgs e)
        {
            if (!started)
            {
                return;
            }

            started = false;
            context.EnvironmentChanged -= OnEnvironmentChanged;
            root.MouseLeftButtonUp -= OnClicked;
            timer.Tick -= Tick;
            timer.Stop();
        }

        void OnEnvironmentChanged()
        {
            brush.Color = context.Environment.ForegroundColor;
        }

        void OnClicked(object sender, MouseButtonEventArgs e)
        {
            CopyToClipboard(text.Text);
        }

        root.Loaded += OnLoaded;
        root.Unloaded += OnUnloaded;
        return root;
    }

    /// <summary>Invalid .NET format strings fall back to HH:mm:ss.</summary>
    internal static string ResolveFormat(string? format)
    {
        if (string.IsNullOrWhiteSpace(format))
        {
            return DefaultFormat;
        }

        try
        {
            _ = DateTime.Now.ToString(format);
            return format;
        }
        catch (FormatException)
        {
            return DefaultFormat;
        }
    }

    private static void CopyToClipboard(string text)
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return;
            }
            catch
            {
                // Clipboard busy / locked by another process: retry once, then give up silently.
            }
        }
    }
}