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

        var main = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontWeight = FontWeights.SemiBold,
            FontSize = 44,
            Foreground = foreground,
            HorizontalAlignment = HorizontalAlignment.Center,
            Text = "…",
        };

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
            Children = { main, sub },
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

        void SetOffline()
        {
            main.Text = "–";
            sub.Text = "offline";
        }

        void SetResult(BasaltMetricsResult result)
        {
            bool idle = result.Sleeping || (!result.HasNonZero && result.Current == 0);
            if (idle)
            {
                main.Text = BasaltMetrics.FormatSpeed(0);
                sub.Text = "idle";
                return;
            }

            double value = mode == "average" ? result.Average : result.Current;
            main.Text = BasaltMetrics.FormatSpeed(value);
            sub.Text = mode == "average" ? "tok/s · avg" : "tok/s · now";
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