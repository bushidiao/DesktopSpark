using System.Windows;
using System.Windows.Media;

namespace DesktopSpark.App;

/// <summary>
/// Draws the border band: a rounded outer rectangle with a rounded inner rectangle punched out
/// (even-odd fill), so both outer and inner corners are rounded. Each side has its own
/// thickness (DIP); the inner hole is inset per side and its corner radius shrinks by the
/// largest side inset so the band stays rounded everywhere: inner rounding = configured
/// radius (moves inward with the insets), outer rounding = radius + max side thickness.
/// The corner slivers outside the outer rounded outline are filled with the same brush
/// (outside fill follows the border).
/// </summary>
public sealed class SparkFrame : FrameworkElement
{
    public static readonly DependencyProperty TopThicknessProperty = DependencyProperty.Register(
        nameof(TopThickness), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(9.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RightThicknessProperty = DependencyProperty.Register(
        nameof(RightThickness), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(9.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BottomThicknessProperty = DependencyProperty.Register(
        nameof(BottomThickness), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(9.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LeftThicknessProperty = DependencyProperty.Register(
        nameof(LeftThickness), typeof(double), typeof(SparkFrame),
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

    public double TopThickness
    {
        get => (double)GetValue(TopThicknessProperty);
        set => SetValue(TopThicknessProperty, value);
    }

    public double RightThickness
    {
        get => (double)GetValue(RightThicknessProperty);
        set => SetValue(RightThicknessProperty, value);
    }

    public double BottomThickness
    {
        get => (double)GetValue(BottomThicknessProperty);
        set => SetValue(BottomThicknessProperty, value);
    }

    public double LeftThickness
    {
        get => (double)GetValue(LeftThicknessProperty);
        set => SetValue(LeftThicknessProperty, value);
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

        double top = Math.Max(0.0, TopThickness);
        double right = Math.Max(0.0, RightThickness);
        double bottom = Math.Max(0.0, BottomThickness);
        double left = Math.Max(0.0, LeftThickness);
        double radius = Math.Max(0.0, CornerRadius);
        // Inner hole keeps the configured rounding and moves inward with the insets;
        // the outer rounding grows by the thickest side so both outlines stay rounded
        // (concentric offset curve for uniform insets) at any thickness, including 0.
        double maxSide = Math.Max(top, Math.Max(right, Math.Max(bottom, left)));
        double outerRadius = radius + maxSide;
        var inner = new Rect(left, top, Math.Max(0.0, w - left - right), Math.Max(0.0, h - top - bottom));

        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h), outerRadius, outerRadius));
        geometry.Children.Add(new RectangleGeometry(inner, radius, radius));

        drawingContext.DrawGeometry(ResolveBrush(), null, geometry);

        // Fill the corner slivers outside the outer rounded outline with the SAME
        // brush as the band: the outside fill has no separate setting, it follows
        // the border colour/opacity.
        var outside = new GeometryGroup { FillRule = FillRule.EvenOdd };
        outside.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h), 0, 0));
        outside.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h), radius, radius));
        drawingContext.DrawGeometry(ResolveBrush(), null, outside);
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
        _brush = MakeBrush(Color, BandOpacity);
        return _brush;
    }

    private static System.Windows.Media.Brush MakeBrush(string colorSpec, double opacity)
    {
        byte alpha = (byte)Math.Round(Math.Clamp(opacity, 0.0, 1.0) * 255);
        System.Windows.Media.Color color;
        try
        {
            color = System.Windows.Media.ColorConverter.ConvertFromString(colorSpec) is System.Windows.Media.Color c
                ? c
                : System.Windows.Media.Colors.Black;
        }
        catch (FormatException)
        {
            color = System.Windows.Media.Colors.Black;
        }

        color.A = alpha;
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}