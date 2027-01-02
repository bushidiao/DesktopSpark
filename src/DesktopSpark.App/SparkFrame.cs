using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DesktopSpark.App;

/// <summary>
/// Draws the border band: a rounded outer rectangle with a rounded inner rectangle punched out
/// (even-odd fill), so both outer and inner corners are rounded. Each side has its own
/// thickness (DIP); the inner hole is inset per side and each corner rounds independently:
/// inner rounding = the configured per-corner radius, outer rounding grows by the largest
/// adjacent side thickness (radius + max(top,left) etc.). The corner slivers outside the outer
/// rounded outline always get the same fill as the band (outside fill follows the border).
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

    public static readonly DependencyProperty CornerRadiusTopLeftProperty = DependencyProperty.Register(
        nameof(CornerRadiusTopLeft), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(24.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CornerRadiusTopRightProperty = DependencyProperty.Register(
        nameof(CornerRadiusTopRight), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(24.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CornerRadiusBottomRightProperty = DependencyProperty.Register(
        nameof(CornerRadiusBottomRight), typeof(double), typeof(SparkFrame),
        new FrameworkPropertyMetadata(24.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CornerRadiusBottomLeftProperty = DependencyProperty.Register(
        nameof(CornerRadiusBottomLeft), typeof(double), typeof(SparkFrame),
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

    public double CornerRadiusTopLeft
    {
        get => (double)GetValue(CornerRadiusTopLeftProperty);
        set => SetValue(CornerRadiusTopLeftProperty, value);
    }

    public double CornerRadiusTopRight
    {
        get => (double)GetValue(CornerRadiusTopRightProperty);
        set => SetValue(CornerRadiusTopRightProperty, value);
    }

    public double CornerRadiusBottomRight
    {
        get => (double)GetValue(CornerRadiusBottomRightProperty);
        set => SetValue(CornerRadiusBottomRightProperty, value);
    }

    public double CornerRadiusBottomLeft
    {
        get => (double)GetValue(CornerRadiusBottomLeftProperty);
        set => SetValue(CornerRadiusBottomLeftProperty, value);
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

    /// <summary>
    /// Sets the four side thicknesses (DIP). animate:false clears any running animation
    /// and assigns directly; animate:true runs a 350 ms MD3E spatial (BackEase EaseOut,
    /// <see cref="M3Motion.Spatial"/>) animation per side — WPF retargets from the current
    /// animated value, so rapid focus switches stay smooth. BackEase undershoot below 0
    /// is safe: <see cref="OnRender"/> clamps each side with Math.Max(0).
    /// </summary>
    public void SetThickness(double top, double right, double bottom, double left, bool animate)
    {
        SetThicknessAnimated(TopThicknessProperty, top, animate);
        SetThicknessAnimated(RightThicknessProperty, right, animate);
        SetThicknessAnimated(BottomThicknessProperty, bottom, animate);
        SetThicknessAnimated(LeftThicknessProperty, left, animate);
    }

    /// <summary>
    /// Sets the four corner radii (DIP) with the same treatment as <see cref="SetThickness"/>:
    /// animate:false assigns directly after clearing any running animation; animate:true runs
    /// the identical 350 ms MD3E spatial curve so radius switches glide exactly like thickness.
    /// </summary>
    public void SetCornerRadius(double topLeft, double topRight, double bottomRight, double bottomLeft, bool animate)
    {
        SetThicknessAnimated(CornerRadiusTopLeftProperty, topLeft, animate);
        SetThicknessAnimated(CornerRadiusTopRightProperty, topRight, animate);
        SetThicknessAnimated(CornerRadiusBottomRightProperty, bottomRight, animate);
        SetThicknessAnimated(CornerRadiusBottomLeftProperty, bottomLeft, animate);
    }

    private void SetThicknessAnimated(DependencyProperty property, double value, bool animate)
    {
        if (!animate)
        {
            BeginAnimation(property, null);
            SetValue(property, value);
            return;
        }

        BeginAnimation(property, new DoubleAnimation(value, TimeSpan.FromMilliseconds(350))
        {
            EasingFunction = M3Motion.Spatial,
        });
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
        double rTL = Math.Max(0.0, CornerRadiusTopLeft);
        double rTR = Math.Max(0.0, CornerRadiusTopRight);
        double rBR = Math.Max(0.0, CornerRadiusBottomRight);
        double rBL = Math.Max(0.0, CornerRadiusBottomLeft);
        // Outer corners round by their own configured radius plus the largest adjacent side
        // thickness; pairwise clamps keep adjacent arcs from overlapping on a shared edge.
        double cap = Math.Max(1.0, Math.Min(w, h) / 2.0 - 1.0);
        double roTL = Math.Min(OuterRadius(rTL, top, left, cap), cap);
        double roTR = Math.Min(OuterRadius(rTR, top, right, cap), cap);
        double roBR = Math.Min(OuterRadius(rBR, bottom, right, cap), cap);
        double roBL = Math.Min(OuterRadius(rBL, bottom, left, cap), cap);
        ClampCorners(ref roTL, ref roTR, ref roBR, ref roBL, w, h);
        double iw = Math.Max(0.0, w - left - right);
        double ih = Math.Max(0.0, h - top - bottom);
        var inner = new Rect(left, top, iw, ih);

        // Inner hole keeps the configured per-corner rounding (clamped to the hole size).
        double icap = Math.Max(0.0, Math.Min(iw, ih) / 2.0 - 0.5);
        double riTL = Math.Min(rTL, icap);
        double riTR = Math.Min(rTR, icap);
        double riBR = Math.Min(rBR, icap);
        double riBL = Math.Min(rBL, icap);
        ClampCorners(ref riTL, ref riTR, ref riBR, ref riBL, iw, ih);

        Geometry outerPath = BuildRoundedPath(0, 0, w, h, roTL, roTR, roBR, roBL);
        var geometry = new GeometryGroup { FillRule = FillRule.EvenOdd };
        geometry.Children.Add(outerPath);
        geometry.Children.Add(BuildRoundedPath(left, top, iw, ih, riTL, riTR, riBR, riBL));

        var outside = new GeometryGroup { FillRule = FillRule.EvenOdd };
        outside.Children.Add(new RectangleGeometry(new Rect(0, 0, w, h), 0, 0));
        outside.Children.Add(outerPath);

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

    /// <summary>Scales down adjacent corner radii that together exceed a shared edge.</summary>
    private static void ClampCorners(ref double tl, ref double tr, ref double br, ref double bl, double w, double h)
    {
        if (tl + tr > w && tl + tr > 0)
        {
            double f = w / (tl + tr);
            tl *= f;
            tr *= f;
        }

        if (bl + br > w && bl + br > 0)
        {
            double f = w / (bl + br);
            bl *= f;
            br *= f;
        }

        if (tl + bl > h && tl + bl > 0)
        {
            double f = h / (tl + bl);
            tl *= f;
            bl *= f;
        }

        if (tr + br > h && tr + br > 0)
        {
            double f = h / (tr + br);
            tr *= f;
            br *= f;
        }
    }

    /// <summary>Clockwise rounded rectangle at (x, y) with per-corner radii (tl, tr, br, bl).</summary>
    private static Geometry BuildRoundedPath(double x, double y, double w, double h, double tl, double tr, double br, double bl)
    {
        var fig = new PathFigure
        {
            StartPoint = new System.Windows.Point(x, y + tl),
            IsClosed = true,
            IsFilled = true,
        };
        fig.Segments.Add(new ArcSegment(new System.Windows.Point(x + tl, y), new System.Windows.Size(tl, tl), 0, false, SweepDirection.Clockwise, false));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(x + w - tr, y), true));
        fig.Segments.Add(new ArcSegment(new System.Windows.Point(x + w, y + tr), new System.Windows.Size(tr, tr), 0, false, SweepDirection.Clockwise, false));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(x + w, y + h - br), true));
        fig.Segments.Add(new ArcSegment(new System.Windows.Point(x + w - br, y + h), new System.Windows.Size(br, br), 0, false, SweepDirection.Clockwise, false));
        fig.Segments.Add(new LineSegment(new System.Windows.Point(x + bl, y + h), true));
        fig.Segments.Add(new ArcSegment(new System.Windows.Point(x, y + h - bl), new System.Windows.Size(bl, bl), 0, false, SweepDirection.Clockwise, false));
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