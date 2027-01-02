using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using DesktopSpark.Widgets;

namespace Widgets.BasaltSpeed;

/// <summary>
/// Sample widget: live token/s decode speed from a Basalt llama.cpp-style /metrics endpoint.
/// Polls every pollSeconds seconds (>= 5), left-click forces an immediate refresh.
/// </summary>
public sealed class BasaltSpeedWidget : ISparkWidget
{
    private const string DefaultBaseUrl = "http://127.0.0.1:8080";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };

    // Last successfully decoded speed, shared across view rebuilds (plan switches swap the view
    // in place): a fresh view prefills this instead of showing "…" until the first poll lands.
    private static double _staticLastGood;

    public string Id => "basalt-speed";

    public string DisplayName => "Basalt Speed";

    public double PreferredAspect => 3.2;

    public IReadOnlyList<WidgetSetting> Settings { get; } = new[]
    {
        new WidgetSetting { Key = "baseUrl", Label = "Metrics 地址", Kind = WidgetSettingKind.Text, DefaultValue = DefaultBaseUrl },
        new WidgetSetting { Key = "pollSeconds", Label = "轮询间隔(秒)", Kind = WidgetSettingKind.Integer, DefaultValue = "5" },
        new WidgetSetting { Key = "mode", Label = "显示模式", Kind = WidgetSettingKind.Choice, DefaultValue = "current", Choices = new[] { "current", "average" } },
        new WidgetSetting { Key = "averageWindow", Label = "均值窗口(样本数)", Kind = WidgetSettingKind.Integer, DefaultValue = "10" },
        new WidgetSetting { Key = "weight", Label = "字重", Kind = WidgetSettingKind.Choice, DefaultValue = "SemiBold", Choices = new[] { "Light", "Normal", "SemiBold", "Bold" } },
        new WidgetSetting { Key = "sizePercent", Label = "数字字号(%)", Kind = WidgetSettingKind.Integer, DefaultValue = "100" },
        new WidgetSetting { Key = "transition", Label = "切换效果", Kind = WidgetSettingKind.Choice, DefaultValue = "direct", Choices = new[] { "direct", "blur" } },
        new WidgetSetting { Key = "showIcon", Label = "速度图标", Kind = WidgetSettingKind.Choice, DefaultValue = "show", Choices = new[] { "show", "hide" } },
    };

    public FrameworkElement CreateView(WidgetContext context)
    {
        string baseUrl = context.GetSetting("baseUrl", DefaultBaseUrl);
        int pollSeconds = ClampInt(context.GetSetting("pollSeconds", "5"), 5, 60, 5);
        int averageWindow = ClampInt(context.GetSetting("averageWindow", "10"), 1, 120, 10);
        string mode = context.GetSetting("mode", "current");
        if (mode != "current" && mode != "average")
        {
            mode = "current";
        }

        var foreground = new SolidColorBrush(context.Environment.ForegroundColor);

        string transitionSetting = context.GetSetting("transition", "direct").Trim().ToLowerInvariant();
        TextTransition.Mode transitionMode = transitionSetting switch
        {
            "blur" => TextTransition.Mode.Blur,
            _ => TextTransition.Mode.Direct, // unknown/removed values (e.g. legacy "scroll") fall back to direct
        };

        string weightSetting = context.GetSetting("weight", "SemiBold");
        FontWeight weight = weightSetting.Trim().ToLowerInvariant() switch
        {
            "light" => FontWeights.Light,
            "normal" => FontWeights.Normal,
            "bold" => FontWeights.Bold,
            _ => FontWeights.SemiBold,
        };

        bool showIcon = context.GetSetting("showIcon", "show").Trim().ToLowerInvariant() != "hide";

        // Layout follows the band orientation: horizontal edges (top/bottom) are short in
        // height, so they get a single inline line with the unit left of the number; vertical
        // edges (left/right) are narrow in width but tall, so they get the stacked two-line
        // layout. Font sizes are proportional to the band thickness; vertical bands cap the
        // main line against the band width (the tight axis there).
        bool horizontal = context.Edge.Trim().ToLowerInvariant() is "top" or "bottom";
        // Token-number font size percentage: scales the thickness-proportional main line (and
        // the derived unit font) with a 40..200 clamp, like the clock widget's sizePercent.
        int sizePercent = ClampInt(context.GetSetting("sizePercent", "100"), 40, 200, 100);
        double sizeScale = sizePercent / 100.0;
        double ComputeMainFont(double bandDip) => Math.Min(44.0 * sizeScale, bandDip * (horizontal ? 0.65 : 0.38) * sizeScale);
        double ComputeUnitFont(double mainFont) => mainFont * 0.5;

        double bandDip = context.Environment.ThicknessDip;
        if (bandDip <= 0)
        {
            bandDip = 32;
        }

        // The speed line goes through a per-character transition host (direct / blur / scroll):
        // only digits that actually change get the effect; the state sub-line swaps instantly.
        Func<TextBlock> charFactory = () => new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontWeight = weight,
            Foreground = foreground,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var transition = new TextTransition(charFactory, ComputeMainFont(bandDip));
        transition.SetMode(transitionMode);
        transition.SetInitial(_staticLastGood > 0 ? BasaltMetrics.FormatSpeed(_staticLastGood) : "…");
        // Optical centre: digit mass sits in the upper part of the fixed-height line box, so on
        // horizontal edges nudge the number row down to share the unit's visual centre.
        if (horizontal)
        {
            transition.Host.Margin = new Thickness(0, Math.Max(1.0, ComputeMainFont(bandDip) * 0.05), 0, 0);
        }

        // Unit label simplified to a plain "tok/s"; on horizontal edges it sits inline left
        // of the number, on vertical edges as the second line.
        var unit = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontWeight = weight,
            FontSize = ComputeUnitFont(ComputeMainFont(bandDip)),
            Opacity = 0.78,
            Foreground = foreground,
            Text = "tok/s",
            // Horizontal edges: unit shares the number's vertical centre line; vertical edges:
            // centered below the number.
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = horizontal ? new Thickness(Math.Max(4.0, ComputeUnitFont(ComputeMainFont(bandDip)) * 0.6), 0, 0, 0)
                                : new Thickness(0, Math.Max(1.0, bandDip * 0.04), 0, 0),
        };

        // Optional speed gauge icon (vector path, no font/resource dependency inside the plugin
        // DLL): left of the number on horizontal edges, above it on vertical ones.
        FrameworkElement? icon = null;
        if (showIcon)
        {
            double iconDip = Math.Clamp(bandDip * 0.42, 10.0, 28.0);
            var gaugeCanvas = new Canvas { Width = 24, Height = 24 };
            var arc = new Path
            {
                // 240° arc through the top: left-low → top → right-low.
                Data = Geometry.Parse("M 4.21 16.5 A 9 9 0 1 1 19.79 16.5"),
                Stroke = foreground,
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            var needle = new Path
            {
                Data = Geometry.Parse("M 12 12 L 16.5 4.2"),
                Stroke = foreground,
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            var pivot = new Ellipse { Width = 3.2, Height = 3.2, Fill = foreground };
            Canvas.SetLeft(pivot, 10.4);
            Canvas.SetTop(pivot, 10.4);
            gaugeCanvas.Children.Add(arc);
            gaugeCanvas.Children.Add(needle);
            gaugeCanvas.Children.Add(pivot);
            icon = new Viewbox
            {
                Width = iconDip,
                Height = iconDip,
                Stretch = Stretch.Uniform,
                Child = gaugeCanvas,
                VerticalAlignment = VerticalAlignment.Center,
                // Optical centre: the gauge arc mass sits in the upper half of its canvas, so
                // nudge it down on horizontal edges to share the number's visual centre line.
                Margin = horizontal
                    ? new Thickness(0, Math.Max(1.0, iconDip * 0.04), Math.Max(4.0, ComputeUnitFont(ComputeMainFont(bandDip)) * 0.6), 0)
                    : new Thickness(0, 0, 0, Math.Max(2.0, bandDip * 0.05)),
            };
        }

        StackPanel panel;
        if (horizontal)
        {
            // One horizontal row; icon, number and unit all share the same vertical centre line.
            panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (icon is not null)
            {
                panel.Children.Add(icon);
            }

            panel.Children.Add(transition.Host);
            panel.Children.Add(unit);
        }
        else
        {
            panel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            if (icon is not null)
            {
                panel.Children.Add(icon);
            }

            panel.Children.Add(transition.Host);
            panel.Children.Add(unit);
        }

        var root = new Border
        {
            Background = Brushes.Transparent, // whole band rectangle is clickable
            Cursor = Cursors.Hand,
            ToolTip = baseUrl,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            // Invisible until the first fetch resolves (see Reveal below) so a fresh view never
            // pops "–"/"…" and then jumps to the real number.
            Opacity = 0,
            Child = panel,
        };

        // Reveal-on-value: fade the view in once the first metrics response lands, or after a
        // short fallback timeout when the endpoint is unreachable.
        bool revealed = false;
        DispatcherTimer? revealFallback = null;
        void Reveal()
        {
            if (revealed)
            {
                return;
            }

            revealed = true;
            revealFallback?.Stop();
            root.BeginAnimation(FrameworkElement.OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            });
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(pollSeconds) };
        EventHandler? tickHandler = null;
        CancellationTokenSource? cts = null;
        bool fetching = false;
        double lastGood = _staticLastGood; // last displayed speed, used to prefill when data is missing

        void SetOffline()
        {
            // Unit label is a static "tok/s"; only the number changes here.
            if (lastGood > 0)
            {
                transition.Change(BasaltMetrics.FormatSpeed(lastGood));
            }
            else
            {
                transition.Change("–");
            }
        }

        void SetResult(BasaltMetricsResult result)
        {
            if (result.HasNonZero)
            {
                double value = mode == "average" ? result.Average : result.Current;
                transition.Change(BasaltMetrics.FormatSpeed(value));
                lastGood = value;
                _staticLastGood = value;
                return;
            }

            // No decode data (idle/sleeping): prefer the last prefill speed, then the last known speed.
            if (result.Prefill > 0)
            {
                transition.Change(BasaltMetrics.FormatSpeed(result.Prefill));
                return;
            }

            if (lastGood > 0)
            {
                transition.Change(BasaltMetrics.FormatSpeed(lastGood));
                return;
            }

            transition.Change(BasaltMetrics.FormatSpeed(0));
        }

        async Task FetchAsync()
        {
            if (fetching)
            {
                return; // no re-entry while a request is in flight
            }

            fetching = true;
            try
            {
                if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri? uri))
                {
                    SetOffline();
                    return;
                }

                string url = uri.ToString().TrimEnd('/') + "/metrics";
                using var response = await Http.GetAsync(url, cts?.Token ?? CancellationToken.None);
                if (!response.IsSuccessStatusCode)
                {
                    SetOffline();
                    return;
                }

                string json = await response.Content.ReadAsStringAsync();
                SetResult(BasaltMetrics.Parse(json, averageWindow));
            }
            catch (Exception)
            {
                // Timeout / connection refused / bad JSON / cancelled: never let it reach the UI.
                SetOffline();
            }
            finally
            {
                fetching = false;
                Reveal(); // first response (success or failure) resolved: show the value
            }
        }

        void OnLoaded(object sender, RoutedEventArgs e)
        {
            context.EnvironmentChanged += OnEnvironmentChanged;
            root.MouseLeftButtonUp += OnClicked;
            if (tickHandler is not null)
            {
                timer.Tick -= tickHandler; // defensive: re-loaded without unloaded
            }

            cts?.Cancel();
            cts?.Dispose();
            tickHandler = (_, _) => _ = FetchAsync();
            timer.Tick += tickHandler;
            cts = new CancellationTokenSource();
            _ = FetchAsync(); // immediate first pull
            timer.Start();
            revealFallback = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            revealFallback.Tick += (_, _) => Reveal(); // unreachable endpoint: don't stay blank
            revealFallback.Start();
        }

        void OnUnloaded(object sender, RoutedEventArgs e)
        {
            context.EnvironmentChanged -= OnEnvironmentChanged;
            root.MouseLeftButtonUp -= OnClicked;
            if (tickHandler is not null)
            {
                timer.Tick -= tickHandler;
            }

            timer.Stop();
            revealFallback?.Stop();
            cts?.Cancel();
            cts?.Dispose();
            cts = null;
        }

        void OnEnvironmentChanged()
        {
            foreground.Color = context.Environment.ForegroundColor;
            double band = context.Environment.ThicknessDip;
            if (band <= 0)
            {
                band = 32;
            }

            double mainFont = ComputeMainFont(band);
            transition.SetFontSize(mainFont); // band thickness may have changed with the profile
            unit.FontSize = ComputeUnitFont(mainFont);
            if (icon is Viewbox iconBox)
            {
                double iconDip = Math.Clamp(band * 0.42, 10.0, 28.0);
                iconBox.Width = iconDip;
                iconBox.Height = iconDip;
            }
        }

        void OnClicked(object sender, MouseButtonEventArgs e)
        {
            _ = FetchAsync(); // force refresh now, don't wait for the timer
        }

        root.Loaded += OnLoaded;
        root.Unloaded += OnUnloaded;
        return root;
    }

    private static int ClampInt(string? raw, int min, int max, int fallback)
    {
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
        {
            return fallback;
        }

        return Math.Clamp(value, min, max);
    }
}