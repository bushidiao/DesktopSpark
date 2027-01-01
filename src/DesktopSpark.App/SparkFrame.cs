using System.Windows;
using System.Windows.Media;

namespace DesktopSpark.App;

/// <summary>
/// Draws the border band: a rounded outer rectangle with a rounded inner rectangle punched out
/// (even-odd fill), so both outer and inner corners are rounded. Each side has its own
/// thickness (DIP); the inner hole is inset per side and its corner radius shrinks by the
/// largest side inset so the band stays rounded everywhere: inner rounding = configured
/// radius (moves inward with the insets), each outer corner rounds by its own adjacent
/// side pair (radius + max(top,left) etc.). The corner slivers outside the outer rounded
/// outline always get the same fill as the band (outside fill follows the border).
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

    /// <summary>Blurred backdrop fill for frosted-glass mode; null = solid colour band.</summary>
    public static readonly DependencyProperty FrostedBackdropProperty = DependencyProperty.Register(
        nameof(FrostedBackdrop), typeof(System.Windows.Media.Brush), typeof(SparkFrame),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// True when DWM blur-behind paints the band: the WPF side then draws nothing, so the
    /// compositor's blur of the desktop shows through the transparent band and slivers.
    /// </summary>
    public static readonly DependencyProperty ApiBlurProperty = DependencyProperty.Register(
        nameof(ApiBlur), typeof(bool), typeof(SparkFrame),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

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

    public System.Windows.Media.Brush? FrostedBackdrop
    {
        get => (System.Windows.Media.Brush?)GetValue(FrostedBackdropProperty);
        set => SetValue(FrostedBackdropProperty, value);
    }

    public bool ApiBlur
    {
        get => (bool)GetValue(ApiBlurProperty);
        set => SetValue(ApiBlurProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        if (ApiBlur)
        {
            // Frosted glass = DWM blur-behind over the band + corner slivers: draw nothing
            // so the compositor's blur of the desktop shows through the transparent band.
            return;
        }

        double top = Math.Max(0.0, TopThickness);
        double right = Math.Max(0.0, RightThickness);
        double bottom = Math.Max(0.0, BottomThickness);
        double left = Math.Max(0.0, LeftThickness);
        double radius = Math.Max(0.0, CornerRadius);
        // Inner hole keeps the configured rounding and moves inward with the insets;
        // each outer corner rounds by its own pair of adjacent side thicknesses
        // (radius + max(top,left) etc.), clamped so the arcs stay valid.
        double cap = Math.Max(1.0, Math.Min(w, h) / 2.0 - 1.0);
        double roTL = OuterRadius(radius, top, left, cap);
        double roTR = OuterRadius(radius, top, right, cap);
        double roBR = OuterRadius(radius, bottom, right, cap);
        double roBL = OuterRadius(radius, bottom, left, cap);
        var inner = new Rect(left, top, Math.Max(0.0, w - left - right), Math.Max(0.0, h - top - bottom));

        Geometry outerPath = BuildRoundedPath(w, h, roTL, roTR, roBR, roBL);
        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geometry.Children.Add(outerPath);
        geometry.Children.Add(new RectangleGeometry(inner, radius, radius));

        var outside = new GeometryGroup { FillRule = FillRule.EvenOdd };
        outside.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h), 0, 0));
        outside.Children.Add(outerPath);

        if (FrostedBackdrop is System.Windows.Media.Brush backdrop)
        {
            // Frosted glass: the blurred backdrop alone. A colour tint over it made the
            // border read as a coloured ring even with wallpaper colour off; the colour
            // shows through the band only in solid mode (Color, incl. the wallpaper
            // average). The slivers outside the rounded outline get the SAME fill.
            drawingContext.DrawGeometry(backdrop, null, geometry);
            drawingContext.DrawGeometry(backdrop, null, outside);
            return;
        }

        drawingContext.DrawGeometry(ResolveBrush(), null, geometry);

        // Fill the corner slivers outside the outer rounded outline with the SAME
        // brush as the band: the outside fill has no separate setting, it follows
        // the border colour/opacity.
        drawingContext.DrawGeometry(ResolveBrush(), null, outside);
    }

    private static double OuterRadius(double radius, double sideA, double sideB, double cap)
    {
        return Math.Min(radius + Math.Max(sideA, sideB), cap);
    }

    /// <summary>Clockwise rounded rectangle with per-corner radii (tl, tr, br, bl).</summary>
    private static Geometry BuildRoundedPath(double w, double h, double tl, double tr, double br, double bl)
    {
        var fig = new PathFigure
        {
            StartPoint = new System.Windows.Point(0, tl),
            IsClosed = true,
            IsFilled = true,
        };
        fig.Segments.Add(new ArcSegment(new System.Windows.Point(tl, 0), new System.Windows.Size(tl, tl), 0, false, SweepDirection.Clockwise, false));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w - tr, 0), true));
        fig.Segments.Add(new ArcSegment(new System.Windows.Point(w, tr), new System.Windows.Size(tr, tr), 0, false, SweepDirection.Clockwise, false));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(w, h - br), true));
        fig.Segments.Add(new ArcSegment(new System.Windows.Point(w - br, h), new System.Windows.Size(br, br), 0, false, SweepDirection.Clockwise, false));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(bl, h), true));
        fig.Segments.Add(new ArcSegment(new System.Windows.Point(0, h - bl), new System.Windows.Size(bl, bl), 0, false, SweepDirection.Clockwise, false));
        var path = new PathGeometry();
        path.Figures.Add(fig);
        return path;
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