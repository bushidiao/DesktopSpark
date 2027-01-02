using System.Globalization;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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

    public string Id => "basalt-speed";

    public string DisplayName => "Basalt Speed";

    public double PreferredAspect => 3.2;

    public IReadOnlyList<WidgetSetting> Settings { get; } = new[]
    {
        new WidgetSetting { Key = "baseUrl", Label = "Metrics 地址", Kind = WidgetSettingKind.Text, DefaultValue = DefaultBaseUrl },
        new WidgetSetting { Key = "pollSeconds", Label = "轮询间隔(秒)", Kind = WidgetSettingKind.Integer, DefaultValue = "5" },
        new WidgetSetting { Key = "mode", Label = "显示模式", Kind = WidgetSettingKind.Choice, DefaultValue = "current", Choices = new[] { "current", "average" } },
        new WidgetSetting { Key = "averageWindow", Label = "均值窗口(样本数)", Kind = WidgetSettingKind.Integer, DefaultValue = "10" },
        new WidgetSetting { Key = "transition", Label = "切换效果", Kind = WidgetSettingKind.Choice, DefaultValue = "direct", Choices = new[] { "direct", "blur", "scroll" } },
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
            "scroll" => TextTransition.Mode.Scroll,
            _ => TextTransition.Mode.Direct,
        };

        // The speed line goes through a transition host (direct / blur / scroll); the state
        // sub-line swaps instantly since it changes rarely.
        Func<TextBlock> lineFactory = () => new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontWeight = FontWeights.SemiBold,
            FontSize = 44,
            Foreground = foreground,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var transition = new TextTransition(lineFactory, 44 * 1.35);
        transition.SetMode(transitionMode);
        var initialLine = lineFactory();
        initialLine.Text = "…";
        transition.SetInitial(initialLine);

        var sub = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 18,
            Opacity = 0.78,
            Foreground = foreground,
            HorizontalAlignment = HorizontalAlignment.Center,
            Text = "…",
        };

        var panel = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { transition.Host, sub },
        };

        var root = new Border
        {
            Background = Brushes.Transparent, // whole band rectangle is clickable
            Cursor = Cursors.Hand,
            ToolTip = baseUrl,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Child = panel,
            },
        };

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(pollSeconds) };
        EventHandler? tickHandler = null;
        CancellationTokenSource? cts = null;
        bool fetching = false;
        double lastGood = 0; // last displayed speed, used to prefill when data is missing

        void SetOffline()
        {
            if (lastGood > 0)
            {
                transition.Change(BasaltMetrics.FormatSpeed(lastGood));
                sub.Text = "offline · last";
            }
            else
            {
                transition.Change("–");
                sub.Text = "offline";
            }
        }

        void SetResult(BasaltMetricsResult result)
        {
            if (result.HasNonZero)
            {
                double value = mode == "average" ? result.Average : result.Current;
                transition.Change(BasaltMetrics.FormatSpeed(value));
                sub.Text = mode == "average" ? "tok/s · avg" : "tok/s · now";
                lastGood = value;
                return;
            }

            // No decode data (idle/sleeping): prefer the last prefill speed, then the last known speed.
            if (result.Prefill > 0)
            {
                transition.Change(BasaltMetrics.FormatSpeed(result.Prefill));
                sub.Text = "prefill tok/s";
                return;
            }

            if (lastGood > 0)
            {
                transition.Change(BasaltMetrics.FormatSpeed(lastGood));
                sub.Text = "tok/s · last";
                return;
            }

            transition.Change(BasaltMetrics.FormatSpeed(0));
            sub.Text = "idle";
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
            cts?.Cancel();
            cts?.Dispose();
            cts = null;
        }

        void OnEnvironmentChanged()
        {
            foreground.Color = context.Environment.ForegroundColor;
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