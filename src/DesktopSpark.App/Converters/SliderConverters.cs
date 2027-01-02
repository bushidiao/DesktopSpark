using System;
using System.Globalization;
using System.Windows.Data;

namespace DesktopSpark.App.Converters;

/// <summary>
/// MD3E slider active-fill width: maps (ActualWidth, Value, Minimum, Maximum) to the pixel
/// width of the primary fill so its right edge stays aligned with the thumb center across
/// the whole travel (fill starts at half-thumb, ends at width minus half-thumb).
/// </summary>
public sealed class SliderFractionWidthConverter : IMultiValueConverter
{
    public const double ThumbSize = 28; // must match the thumb circle in Themes/M3Slider.xaml

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values is null || values.Length < 4)
        {
            return 0.0;
        }

        double width = values[0] is double w ? w : 0;
        double value = values[1] is double v ? v : 0;
        double min = values[2] is double mn ? mn : 0;
        double max = values[3] is double mx ? mx : 1;
        if (max <= min || width <= ThumbSize)
        {
            return Math.Max(0, width * ((value - min) / Math.Max(1e-9, max - min)));
        }

        double fraction = (value - min) / (max - min);
        return ThumbSize / 2 + fraction * (width - ThumbSize);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Renders the slider value as a "NN%" label for the MD3E hover value bubble.</summary>
public sealed class SliderPercentTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is double v ? $"{(int)Math.Round(v * 100)}%" : string.Empty;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}