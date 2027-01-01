using System.Windows;
using System.Windows.Interop;
using DesktopSpark.Interop;

namespace DesktopSpark.App;

/// <summary>Creates (and rebuilds) one <see cref="OverlayWindow"/> per monitor.</summary>
public static class OverlayManager
{
    private static readonly List<OverlayWindow> Overlays = new();
    private static FrameSettings _settings = new();

    public static IReadOnlyList<OverlayWindow> OpenWindows => Overlays;

    /// <summary>The live settings instance shared with the settings GUI.</summary>
    public static FrameSettings Settings => _settings;

    /// <summary>
    /// Focus key of the currently focused app ("desktop", lowercase exe name, or null).
    /// New overlays initialise their thickness from this when they are built.
    /// </summary>
    public static string? FocusKey { get; private set; }

    /// <summary>Focus changed (FocusTracker): restyle every overlay's border thickness.</summary>
    public static void OnFocusChanged(string? key)
    {
        FocusKey = key;
        foreach (OverlayWindow window in Overlays)
        {
            window.RefreshThickness();
        }
    }

    /// <summary>Push the shared settings into every open overlay (GUI Apply button).</summary>
    public static void Refresh()
    {
        foreach (OverlayWindow window in Overlays)
        {
            window.ApplySettings();
        }
    }

    public static void ShowAll(FrameSettings settings)
    {
        _settings = settings;
        Build();
    }

    /// <summary>Called after a display change: drop the old overlays and create them again.</summary>
    public static void Rebuild() => Build();

    public static void SetClickThrough(bool clickThrough)
    {
        foreach (OverlayWindow window in Overlays)
        {
            Win32.ApplyOverlayStyle(new WindowInteropHelper(window).Handle, clickThrough);
        }
    }

    private static bool _visible = true;

    /// <summary>Ctrl+Alt+V: show/hide every overlay frame.</summary>
    public static void ToggleVisibility()
    {
        _visible = !_visible;
        foreach (OverlayWindow window in Overlays)
        {
            if (_visible)
            {
                window.Show();
            }
            else
            {
                window.Hide();
            }
        }
    }

    private static void Build()
    {
        foreach (OverlayWindow window in Overlays)
        {
            window.Closed -= OnClosed;
            window.Close();
        }

        Overlays.Clear();

        foreach (MonitorDescriptor monitor in Monitors.GetAll())
        {
            // New overlays initialise their thickness from the current FocusKey
            // (OverlayWindow.InitializeOverlay → ApplyGeometry → ApplyThickness).
            var window = new OverlayWindow(_settings, monitor);
            window.Closed += OnClosed;
            Overlays.Add(window);
            window.Show();
        }
    }

    private static void OnClosed(object? sender, EventArgs e)
    {
        if (sender is OverlayWindow window)
        {
            Overlays.Remove(window);
        }
    }
}