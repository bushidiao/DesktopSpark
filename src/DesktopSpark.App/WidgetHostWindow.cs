using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using DesktopSpark.Interop;
using DesktopSpark.Widgets;

namespace DesktopSpark.App;

/// <summary>
/// One widget placement's host window: a small transparent, topmost, never-activating window
/// sitting on a border band edge. The plugin view inside receives native mouse input (WM_NCHITTEST
/// left alone, non-null transparent background so the whole rect is hit), while WM_MOUSEACTIVATE
/// answers MA_NOACTIVATE so a click never steals the foreground from the app FocusTracker keys
/// profiles off. Position and size are driven by four double dependency properties: every change
/// pushes a SetWindowPos in physical pixels, so a DoubleAnimation on a property glides the window
/// exactly like the border band's own thickness animation.
/// </summary>
public sealed class WidgetHostWindow : Window
{
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int WM_DPICHANGED = 0x02E0;

    // Blur radius at the ends of the show/hide transition (0 when fully settled).
    private const double BlurRadius = 16;
    private const int MA_NOACTIVATE = 3;

    /// <summary>Canonical edge token: "top", "right", "bottom" or "left" (blank/unknown → "top").</summary>
    public static string NormalizeEdge(string? edge) => edge?.Trim().ToLowerInvariant() switch
    {
        "right" => "right",
        "bottom" => "bottom",
        "left" => "left",
        _ => "top",
    };

    public static readonly DependencyProperty HostXProperty = DependencyProperty.Register(
        nameof(HostX), typeof(double), typeof(WidgetHostWindow), new PropertyMetadata(0.0, OnRectChanged));

    public static readonly DependencyProperty HostYProperty = DependencyProperty.Register(
        nameof(HostY), typeof(double), typeof(WidgetHostWindow), new PropertyMetadata(0.0, OnRectChanged));

    public static readonly DependencyProperty HostWidthProperty = DependencyProperty.Register(
        nameof(HostWidth), typeof(double), typeof(WidgetHostWindow), new PropertyMetadata(0.0, OnRectChanged));

    public static readonly DependencyProperty HostHeightProperty = DependencyProperty.Register(
        nameof(HostHeight), typeof(double), typeof(WidgetHostWindow), new PropertyMetadata(0.0, OnRectChanged));

    public double HostX
    {
        get => (double)GetValue(HostXProperty);
        set => SetValue(HostXProperty, value);
    }

    public double HostY
    {
        get => (double)GetValue(HostYProperty);
        set => SetValue(HostYProperty, value);
    }

    public double HostWidth
    {
        get => (double)GetValue(HostWidthProperty);
        set => SetValue(HostWidthProperty, value);
    }

    public double HostHeight
    {
        get => (double)GetValue(HostHeightProperty);
        set => SetValue(HostHeightProperty, value);
    }

    /// <summary>Placement context handed to the widget view: static edge/settings plus the live environment.</summary>
    public WidgetContext Context { get; private set; }

    /// <summary>The placement this host currently renders for (the layer compares by value, not reference).</summary>
    public WidgetPlacement Placement { get; set; }

    /// <summary>The descriptor whose view is shown inside the host.</summary>
    public WidgetDescriptor Descriptor { get; }

    // Last rect target pushed to SetWindowPos (physical px), for change detection.
    private int _targetX;
    private int _targetY;
    private int _targetW;
    private int _targetH;

    // AllowsTransparency makes the window layered, and layered windows let mouse input fall
    // through fully transparent (alpha 0) pixels — WindowFromPoint skips them and clicks land on
    // whatever is underneath. A 1/255 alpha background is invisible yet keeps the whole host
    // rect hit-testable, so the widget is clickable everywhere, not just on its glyphs.
    private static readonly SolidColorBrush HitTestBackground = CreateHitTestBackground();

    private static SolidColorBrush CreateHitTestBackground()
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(1, 0, 0, 0));
        brush.Freeze();
        return brush;
    }

    public WidgetHostWindow(WidgetDescriptor descriptor, WidgetPlacement placement, WidgetEnvironment environment)
    {
        Descriptor = descriptor;
        Placement = placement;
        Context = new WidgetContext(NormalizeEdge(placement.Edge), environment, placement.Settings);

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        Background = HitTestBackground;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = false;
        SnapsToDevicePixels = true;
        UseLayoutRounding = true;
        SizeToContent = SizeToContent.Manual;

        // Near-transparent (alpha 1) background keeps the whole host rect hit-testable even
        // where the plugin draws nothing; ClipToBounds stops plugin content painting outside.
        _blur = new BlurEffect { Radius = BlurRadius };
        Content = new Border
        {
            Background = HitTestBackground,
            ClipToBounds = true,
            Effect = _blur,
            Child = descriptor.CreateView(Context),
        };

        // Start invisible + blurred; the first Loaded fades in and unblurs, matching the
        // blur-out played before Hide.
        Opacity = 0;
        Loaded += (_, _) => PlayBlurIn();
        SourceInitialized += OnSourceInitialized;
    }

    private readonly BlurEffect _blur;

    /// <summary>Blur + fade the widget in (first show and re-shows retarget from the current value).</summary>
    private void PlayBlurIn()
    {
        BeginAnimation(OpacityProperty, null);
        _blur.BeginAnimation(BlurEffect.RadiusProperty, null);
        // 600 ms: radius clears linearly while opacity eases OUT fast (ghost appears early),
        // so the early-mid frames show a blurred, mostly-visible widget sharpening into place.
        _blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(400)));
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(400))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    /// <summary>Blur + fade the widget out, then Hide on completion.</summary>
    private void PlayBlurOut(Action? afterHide = null)
    {
        BeginAnimation(OpacityProperty, null);
        _blur.BeginAnimation(BlurEffect.RadiusProperty, null);
        // Mirrored 600 ms: radius rises linearly so the blur stays visible through the middle
        // while opacity eases IN (ghost lingers blurred at high visibility, fades late);
        // hides once the fade completes.
        var opacityOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(400))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn },
        };
        opacityOut.Completed += (_, _) =>
        {
            Hide();
            afterHide?.Invoke();
        };
        BeginAnimation(OpacityProperty, opacityOut);
        // Radius eases OUT so the blur is strong while opacity is still high: without this the
        // blur only peaks at the tail when the widget is already near-invisible (instant vanish).
        _blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(BlurRadius, TimeSpan.FromMilliseconds(400))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    /// <summary>
    /// Quick in-place blur pulse for plan switches that keep the widget on the same edge:
    /// radius 16→0 and opacity 0.4→1 over 300 ms, no hide/re-show cycle.
    /// </summary>
    public void PlayBlurPulseIn()
    {
        BeginAnimation(OpacityProperty, null);
        _blur.BeginAnimation(BlurEffect.RadiusProperty, null);
        _blur.Radius = BlurRadius;
        _blur.BeginAnimation(BlurEffect.RadiusProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(300)));
        BeginAnimation(OpacityProperty, new DoubleAnimation(0.4, 1, TimeSpan.FromMilliseconds(300))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });
    }

    /// <summary>
    /// Swaps the plugin view in place when a plan switch keeps the widget on the same edge:
    /// no blur/fade cycle — fresh view with the new placement and environment, window stays
    /// visible at full opacity with zero blur radius.
    /// </summary>
    public void SwapView(WidgetDescriptor descriptor, WidgetPlacement placement, WidgetEnvironment environment)
    {
        BeginAnimation(OpacityProperty, null);
        Opacity = 1;
        _blur.BeginAnimation(BlurEffect.RadiusProperty, null);
        _blur.Radius = 0;
        Placement = placement;
        // Fresh context per view: the old one snapshotted the previous placement's settings,
        // so setting edits (sizePercent etc.) would never reach the rebuilt view.
        Context = new WidgetContext(NormalizeEdge(placement.Edge), environment, placement.Settings);
        if (Content is Border border)
        {
            border.Child = descriptor.CreateView(Context);
        }
    }

    /// <summary>
    /// Blur + fade out and then dispose the window: the exit used when a plan switch drops the
    /// widget or a settings rebuild replaces it, so disappearing widgets blur away like the
    /// Ctrl+Alt+V hide does instead of vanishing instantly.
    /// &lt;/summary&gt;
    public void BlurOutAndDispose()
    {
        if (!IsVisible)
        {
            Dispose();
            return;
        }

        PlayBlurOut(() => Dispose());
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        Win32.DisableDwmCornerRounding(hwnd);
        Win32.ApplyOverlayStyle(hwnd, clickThrough: false); // topmost | toolwindow | noactivate, hit-testable
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        ApplyRect(); // push the rect computed before the handle existed
    }

    /// <summary>True when (x, y, w, h) equals the last target rect; the layer skips identical SetRects.</summary>
    public bool SameRect(int x, int y, int w, int h) => _targetX == x && _targetY == y && _targetW == w && _targetH == h;

    /// <summary>
    /// Moves/resizes the host to the physical-pixel screen rect. animate:false clears any running
    /// animation and assigns directly; animate:true runs the 350 ms MD3E spatial curve per axis —
    /// WPF retargets from the current animated value, so rapid changes stay smooth.
    /// </summary>
    public void SetRect(int x, int y, int w, int h, bool animate)
    {
        _targetX = x;
        _targetY = y;
        _targetW = Math.Max(1, w);
        _targetH = Math.Max(1, h);

        if (animate)
        {
            Animate(HostXProperty, x);
            Animate(HostYProperty, y);
            Animate(HostWidthProperty, _targetW);
            Animate(HostHeightProperty, _targetH);
            return;
        }

        BeginAnimation(HostXProperty, null);
        BeginAnimation(HostYProperty, null);
        BeginAnimation(HostWidthProperty, null);
        BeginAnimation(HostHeightProperty, null);
        HostX = x;
        HostY = y;
        HostWidth = _targetW;
        HostHeight = _targetH;
    }

    /// <summary>Shows/hides the host together with its overlay, with a blur transition.</summary>
    public void SetVisible(bool visible)
    {
        if (visible)
        {
            if (!IsVisible)
            {
                Show();
            }

            PlayBlurIn();
        }
        else
        {
            PlayBlurOut();
        }
    }

    /// <summary>
    /// Re-raises the host to the top of the topmost band without moving, resizing or activating it.
    /// Other topmost windows (notably the taskbar) can be raised above a host later on; the layer
    /// calls this periodically so widgets sitting inside the taskbar band stay visible and clickable.
    /// </summary>
    public void ReassertTopMost()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        Win32.SetWindowPos(hwnd, Win32.HwndTopMost, 0, 0, 0, 0,
            Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    /// <summary>Pushes a fresh band environment snapshot to the widget view.</summary>
    public void UpdateEnvironment(WidgetEnvironment environment) => Context.UpdateEnvironment(environment);

    /// <summary>Closes the window and releases the view content.</summary>
    public void Dispose()
    {
        try
        {
            Content = null;
            Close();
        }
        catch (Exception)
        {
            // teardown must never throw into the overlay loop
        }
    }

    private void Animate(DependencyProperty property, double target)
    {
        BeginAnimation(property, new DoubleAnimation(target, TimeSpan.FromMilliseconds(350))
        {
            EasingFunction = M3Motion.Spatial,
        });
    }

    private static void OnRectChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is WidgetHostWindow host)
        {
            host.ApplyRect();
        }
    }

    /// <summary>Pushes the current DP rect to the native window in physical pixels.</summary>
    private void ApplyRect()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return; // handle not up yet: OnSourceInitialized pushes it once styles are applied
        }

        int x = (int)Math.Round(HostX);
        int y = (int)Math.Round(HostY);
        int w = Math.Max(1, (int)Math.Round(HostWidth));
        int h = Math.Max(1, (int)Math.Round(HostHeight));
        Win32.SetWindowPos(hwnd, Win32.HwndTopMost, x, y, w, h, Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM_MOUSEACTIVATE:
                // Clicks reach the widget view without activating the window or taking the
                // foreground: FocusTracker switches profiles on focus change, so a stolen
                // foreground would flip the border scheme mid-interaction.
                handled = true;
                return new IntPtr(MA_NOACTIVATE);

            case WM_DPICHANGED:
                // The widget layer recomputes the rect with the new DPI.
                handled = true;
                break;
        }

        return IntPtr.Zero;
    }
}