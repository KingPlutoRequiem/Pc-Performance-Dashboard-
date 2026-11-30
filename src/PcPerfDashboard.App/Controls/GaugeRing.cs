using System.Windows;
using System.Windows.Media;

namespace PcPerfDashboard.App.Controls;

/// <summary>
/// Clean circular arc gauge for Overview cards.
/// </summary>
public sealed class GaugeRing : FrameworkElement
{
    public static readonly DependencyProperty PercentageProperty =
        DependencyProperty.Register(nameof(Percentage), typeof(double), typeof(GaugeRing),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentBrushProperty =
        DependencyProperty.Register(nameof(AccentBrush), typeof(Brush), typeof(GaugeRing),
            new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty =
        DependencyProperty.Register(nameof(TrackBrush), typeof(Brush), typeof(GaugeRing),
            new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ThicknessProperty =
        DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(GaugeRing),
            new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Percentage
    {
        get => (double)GetValue(PercentageProperty);
        set => SetValue(PercentageProperty, value);
    }

    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= Thickness * 2) return;

        double radius = (size - Thickness) / 2.0;
        var center = new Point(ActualWidth / 2.0, ActualHeight / 2.0);

        var trackPen = new Pen(TrackBrush, Thickness);
        trackPen.Freeze();
        dc.DrawEllipse(null, trackPen, center, radius, radius);

        double rawPct = double.IsFinite(Percentage) ? Percentage : 0;
        double pct = Math.Clamp(rawPct, 0, 100);
        if (pct <= 0.1) return;

        if (pct >= 99.9)
        {
            var fullPen = new Pen(AccentBrush, Thickness);
            fullPen.Freeze();
            dc.DrawEllipse(null, fullPen, center, radius, radius);
            return;
        }

        double angleRad = (pct / 100.0) * 2.0 * Math.PI;
        double startAngle = -Math.PI / 2.0;
        double endAngle = startAngle + angleRad;

        var startPt = new Point(center.X + radius * Math.Cos(startAngle), center.Y + radius * Math.Sin(startAngle));
        var endPt = new Point(center.X + radius * Math.Cos(endAngle), center.Y + radius * Math.Sin(endAngle));
        bool isLargeArc = pct > 50.0;

        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(startPt, false, false);
            ctx.ArcTo(endPt, new Size(radius, radius), 0, isLargeArc, SweepDirection.Clockwise, true, false);
        }
        geo.Freeze();

        var accentPen = new Pen(AccentBrush, Thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        accentPen.Freeze();

        dc.DrawGeometry(null, accentPen, geo);
    }
}
