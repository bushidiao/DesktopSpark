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
        new WidgetSetting
        {
            Key = "font",
            Label = "字体",
            Kind = WidgetSettingKind.Text,
            DefaultValue = "Segoe UI",
        },
        new WidgetSetting
        {
            Key = "weight",
            Label = "字重",
            Kind = WidgetSettingKind.Choice,
            DefaultValue = "SemiBold",
            Choices = new[] { "Light", "Normal", "SemiBold", "Bold" },
        },
        new WidgetSetting
        {
            Key = "sizePercent",
            Label = "字号缩放(%)",
            Kind = WidgetSettingKind.Integer,
            DefaultValue = "100",
        },
        new WidgetSetting
        {
            Key = "transition",
            Label = "切换效果",
            Kind = WidgetSettingKind.Choice,
            DefaultValue = "direct",
            Choices = new[] { "direct", "blur", "scroll" },
        },
    };

    public FrameworkElement CreateView(WidgetContext context)
    {
        var brush = new SolidColorBrush(context.Environment.ForegroundColor);
        string format = ResolveFormat(context.GetSetting("format", DefaultFormat));

        string fontFamily = context.GetSetting("font", "Segoe UI");
        if (string.IsNullOrWhiteSpace(fontFamily))
        {
            fontFamily = "Segoe UI";
        }

        string weightSetting = context.GetSetting("weight", "SemiBold");
        FontWeight weight = weightSetting.Trim().ToLowerInvariant() switch
        {
            "light" => FontWeights.Light,
            "normal" => FontWeights.Normal,
            "bold" => FontWeights.Bold,
            _ => FontWeights.SemiBold,
        };

        int sizePercent = ClampPercent(context.GetSetting("sizePercent", "100"));

        string transitionSetting = context.GetSetting("transition", "direct").Trim().ToLowerInvariant();
        TextTransition.Mode transitionMode = transitionSetting switch
        {
            "blur" => TextTransition.Mode.Blur,
            "scroll" => TextTransition.Mode.Scroll,
            _ => TextTransition.Mode.Direct,
        };

        // Font size is proportional to the band thickness so the default (100%) always fits;
        // sizePercent lets the user scale it up (may overflow the band) or down.
        double ComputeFontSize()
        {
            double bandDip = context.Environment.ThicknessDip;
            if (bandDip <= 0)
            {
                return 32;
            }

            return Math.Max(8.0, bandDip * sizePercent / 100.0 * 0.75);
        }

        // One-line text with the configured change transition (direct / blur / scroll).
        Func<TextBlock> lineFactory = () => new TextBlock
        {
            FontFamily = new FontFamily(fontFamily),
            FontWeight = weight,
            FontSize = ComputeFontSize(),
            Foreground = brush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var transition = new TextTransition(lineFactory, Math.Max(8.0, ComputeFontSize() * 1.35));
        transition.SetMode(transitionMode);
        var initialLine = lineFactory();
        initialLine.Text = DateTime.Now.ToString(format);
        transition.SetInitial(initialLine);

        var root = new Border
        {
            Background = Brushes.Transparent, // whole band rectangle is clickable
            Cursor = Cursors.Hand,
            ToolTip = "点击复制时间 / Click to copy time",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = new Viewbox
            {
                Stretch = Stretch.None, // font size is already band-proportional; no extra scaling
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = transition.Host,
            },
        };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
        bool started = false;

        void Tick(object? sender, EventArgs e)
        {
            // Re-align to the next whole-second boundary so ticks never drift or pile up.
            DateTime now = DateTime.Now;
            timer.Interval = TimeSpan.FromMilliseconds(1000 - now.Millisecond);
            transition.Change(DateTime.Now.ToString(format));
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
            double fontSize = ComputeFontSize(); // band thickness may have changed with the profile
            transition.Current.FontSize = fontSize;
            transition.SetLineHeight(Math.Max(8.0, fontSize * 1.35));
        }

        void OnClicked(object sender, MouseButtonEventArgs e)
        {
            CopyToClipboard(transition.CurrentText);
        }

        root.Loaded += OnLoaded;
        root.Unloaded += OnUnloaded;
        return root;
    }

    /// <summary>Size percent setting: clamped to 40..200, invalid values fall back to 100.</summary>
    private static int ClampPercent(string? raw)
    {
        return int.TryParse(raw, out int value) ? Math.Clamp(value, 40, 200) : 100;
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