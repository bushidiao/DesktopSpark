using System.Windows;
using System.Windows.Media;

namespace DesktopSpark.App;

/// <summary>
/// Draws the border band: a rounded outer rectangle with a rounded inner rectangle punched out
/// (even-odd fill), so both outer and inner corners are rounded.
/// All geometry is computed in device-independent units; callers pass DIP thickness/radius.
/// </summary>
public sealed class SparkFrame : FrameworkElement
{
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(9.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(24.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(
        nameof(Color), typeof(string), typeof(SparkFrame),
        new FrameworkPropertyMetadata("#000000", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BandOpacityProperty = DependencyProperty.Register(
        nameof(BandOpacity), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    public string Color
    {
        get => (string)GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    public double BandOpacity
    {
        get => (double)GetValue(BandOpacityProperty);
        set => SetValue(BandOpacityProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        double thickness = Math.Max(1.0, Thickness);
        double radius = Math.Max(0.0, CornerRadius);
        // Keep the band width constant through the corners.
        double innerRadius = Math.Max(0.0, radius - thickness);
        var inner = new Rect(thickness, thickness, Math.Max(0.0, w - 2 * thickness), Math.Max(0.0, h - 2 * thickness));

        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h), radius, radius));
        geometry.Children.Add(new RectangleGeometry(inner, innerRadius, innerRadius));

        drawingContext.DrawGeometry(ResolveBrush(), null, geometry);
    }

    private System.Windows.Media.Brush? _brush;
    private string? _brushKey;
    private double _brushOpacity = -1;

    private System.Windows.Media.Brush ResolveBrush()
    {
        if (_brush is not null && _brushKey == Color && Math.Abs(_brushOpacity - BandOpacity) < 1e-6)
        {
            return _brush;
        }

        _brushKey = Color;
        _brushOpacity = BandOpacity;
        byte alpha = (byte)Math.Round(Math.Clamp(BandOpacity, 0.0, 1.0) * 255);
        System.Windows.Media.Color color;
        try
        {
            color = System.Windows.Media.ColorConverter.ConvertFromString(Color) is System.Windows.Media.Color c
                ? c
                : System.Windows.Media.Colors.Black;
        }
        catch (FormatException)
        {
            color = Colors.Black;
        }

        color.A = alpha;
        _brush = new SolidColorBrush(color);
        _brush.Freeze();
        return _brush;
    }
}
