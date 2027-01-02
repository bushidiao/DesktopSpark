using System.Windows;

namespace DesktopSpark.Widgets;

/// <summary>
/// Contract every DesktopSpark widget plugin implements. A plugin is a .NET class library
/// (net10.0-windows, WPF) that references this assembly, contains one or more public
/// parameterless classes implementing <see cref="ISparkWidget"/>, and is imported into the
/// app as a single DLL file. The host creates one view per placement on a border edge.
/// </summary>
public interface ISparkWidget
{
    /// <summary>Stable unique identifier stored in config.json (e.g. "clock"). Never localized.</summary>
    string Id { get; }

    /// <summary>Human-readable name shown in the settings GUI (e.g. "Clock").</summary>
    string DisplayName { get; }

    /// <summary>
    /// Along-edge size divided by band-thickness size: for a horizontal edge (top/bottom) the
    /// view's width = height x PreferredAspect; for a vertical edge (left/right) the view's
    /// height = width x PreferredAspect. Typical values are 2..4.
    /// </summary>
    double PreferredAspect { get; }

    /// <summary>
    /// Optional configurable parameters. The host renders one editor per setting in the
    /// settings GUI and passes the stored values through <see cref="WidgetContext.Settings"/>.
    /// </summary>
    IReadOnlyList<WidgetSetting> Settings { get; }

    /// <summary>
    /// Builds the visual shown on the border for one placement. The view sits inside a
    /// transparent, clickable host rectangle (mouse input arrives normally); it is stretched to
    /// the placement rectangle, so scale content (e.g. with a Viewbox) when it should follow
    /// the border thickness. Use <see cref="WidgetContext.Environment"/> for the current band
    /// thickness and colours.
    /// </summary>
    FrameworkElement CreateView(WidgetContext context);
}
