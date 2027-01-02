using System.Windows.Media;

namespace DesktopSpark.Widgets;

/// <summary>Kind of a declared widget setting, deciding which editor the host renders.</summary>
public enum WidgetSettingKind
{
    Text,
    Integer,
    Boolean,
    Choice,
}

/// <summary>One configurable parameter a widget declares (stored as a string per placement).</summary>
public sealed class WidgetSetting
{
    /// <summary>Key in the placement's settings map.</summary>
    public string Key { get; init; } = "";

    /// <summary>Label shown next to the editor in the settings GUI.</summary>
    public string Label { get; init; } = "";

    public WidgetSettingKind Kind { get; init; } = WidgetSettingKind.Text;

    /// <summary>Value used when the placement stores no value for <see cref="Key"/>.</summary>
    public string DefaultValue { get; init; } = "";

    /// <summary>Allowed values for <see cref="WidgetSettingKind.Choice"/>.</summary>
    public IReadOnlyList<string> Choices { get; init; } = Array.Empty<string>();
}

/// <summary>Rendered state of the band the widget sits on (a snapshot; a new instance is pushed on change).</summary>
public sealed class WidgetEnvironment
{
    /// <summary>Current thickness of the edge band in DIPs (follows the border thickness).</summary>
    public double ThicknessDip { get; init; }

    /// <summary>Current effective band colour (includes the wallpaper-sampled colour when active).</summary>
    public Color BorderColor { get; init; }

    /// <summary>High-contrast text colour for <see cref="BorderColor"/> (near-white or near-black).</summary>
    public Color ForegroundColor { get; init; }
}

/// <summary>
/// Per-placement context handed to <see cref="ISparkWidget.CreateView"/>: static placement facts
/// plus the live environment, which the host updates through <see cref="UpdateEnvironment"/>.
/// </summary>
public sealed class WidgetContext
{
    public WidgetContext(string edge, WidgetEnvironment environment, IReadOnlyDictionary<string, string>? settings = null)
    {
        Edge = edge;
        Environment = environment;
        var copy = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (settings is not null)
        {
            foreach (KeyValuePair<string, string> pair in settings)
            {
                copy[pair.Key] = pair.Value;
            }
        }

        Settings = copy;
    }

    /// <summary>Edge the widget is placed on: "top", "right", "bottom" or "left".</summary>
    public string Edge { get; }

    /// <summary>Placement settings (values stored in config.json, defaults not merged).</summary>
    public IReadOnlyDictionary<string, string> Settings { get; }

    /// <summary>Current band state; replaced and announced through <see cref="EnvironmentChanged"/>.</summary>
    public WidgetEnvironment Environment { get; private set; }

    /// <summary>Raised on the UI thread whenever the band thickness or colours change.</summary>
    public event Action? EnvironmentChanged;

    /// <summary>Called by the host when the band state changes.</summary>
    public void UpdateEnvironment(WidgetEnvironment environment)
    {
        Environment = environment;
        EnvironmentChanged?.Invoke();
    }

    /// <summary>Stored setting value, or <paramref name="fallback"/> when missing or blank.</summary>
    public string GetSetting(string key, string fallback = "")
    {
        return Settings.TryGetValue(key, out string? value) && !string.IsNullOrWhiteSpace(value) ? value : fallback;
    }
}

/// <summary>Colour helpers shared by the host and widgets.</summary>
public static class WidgetColors
{
    /// <summary>Near-white or near-black, whichever contrasts better with <paramref name="background"/>.</summary>
    public static Color ContrastForeground(Color background)
    {
        double luminance = 0.2126 * background.R + 0.7152 * background.G + 0.0722 * background.B;
        return luminance > 140
            ? Color.FromRgb(0x1A, 0x1A, 0x1A)
            : Color.FromRgb(0xFF, 0xFF, 0xFF);
    }
}
