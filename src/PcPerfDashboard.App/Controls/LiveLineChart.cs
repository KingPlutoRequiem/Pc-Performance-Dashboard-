using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PcPerfDashboard.App.Controls;

/// <summary>
/// Lightweight hardware-accelerated real-time line/area chart using StreamGeometry,
/// with optional interactive crosshair tooltip and mouse-wheel zoom.
/// </summary>
public sealed class LiveLineChart : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty =
        DependencyProperty.Register(nameof(Values), typeof(IReadOnlyList<double>), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SecondaryValuesProperty =
        DependencyProperty.Register(nameof(SecondaryValues), typeof(IReadOnlyList<double>), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LineBrushProperty =
        DependencyProperty.Register(nameof(LineBrush), typeof(Brush), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(Brushes.DodgerBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SecondaryLineBrushProperty =
        DependencyProperty.Register(nameof(SecondaryLineBrush), typeof(Brush), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(Brushes.Orange, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MinValueProperty =
        DependencyProperty.Register(nameof(MinValue), typeof(double), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaxValueProperty =
        DependencyProperty.Register(nameof(MaxValue), typeof(double), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AutoScaleProperty =
        DependencyProperty.Register(nameof(AutoScale), typeof(bool), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowGridProperty =
        DependencyProperty.Register(nameof(ShowGrid), typeof(bool), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitSuffixProperty =
        DependencyProperty.Register(nameof(UnitSuffix), typeof(string), typeof(LiveLineChart),
            new FrameworkPropertyMetadata("%", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty EnableInteractionProperty =
        DependencyProperty.Register(nameof(EnableInteraction), typeof(bool), typeof(LiveLineChart),
            new FrameworkPropertyMetadata(true));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IReadOnlyList<double>? SecondaryValues
    {
        get => (IReadOnlyList<double>?)GetValue(SecondaryValuesProperty);
        set => SetValue(SecondaryValuesProperty, value);
    }

    public Brush LineBrush
    {
        get => (Brush)GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public Brush SecondaryLineBrush
    {
        get => (Brush)GetValue(SecondaryLineBrushProperty);
        set => SetValue(SecondaryLineBrushProperty, value);
    }

    public double MinValue
    {
        get => (double)GetValue(MinValueProperty);
        set => SetValue(MinValueProperty, value);
    }

    public double MaxValue
    {
        get => (double)GetValue(MaxValueProperty);
        set => SetValue(MaxValueProperty, value);
    }

    public bool AutoScale
    {
        get => (bool)GetValue(AutoScaleProperty);
        set => SetValue(AutoScaleProperty, value);
    }

    public bool ShowGrid
    {
        get => (bool)GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public string UnitSuffix
    {
        get => (string)GetValue(UnitSuffixProperty);
        set => SetValue(UnitSuffixProperty, value);
    }

    public bool EnableInteraction
    {
        get => (bool)GetValue(EnableInteractionProperty);
        set => SetValue(EnableInteractionProperty, value);
    }

    private Point? _hoverPoint;
    private double _zoomFactor = 1.0;

    private static readonly Pen GridPen;
    private static readonly Pen CrosshairPen;
    private static readonly Brush TooltipBg;
    private static readonly Brush TooltipBorder;
    private static readonly Typeface LabelTypeface = new("Segoe UI");

    static LiveLineChart()
    {
        var brush = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184));
        brush.Freeze();
        GridPen = new Pen(brush, 1.0) { DashStyle = new DashStyle([3, 4], 0) };
        GridPen.Freeze();

        var crossBrush = new SolidColorBrush(Color.FromArgb(140, 56, 189, 248));
        crossBrush.Freeze();
        CrosshairPen = new Pen(crossBrush, 1.0) { DashStyle = new DashStyle([2, 2], 0) };
        CrosshairPen.Freeze();

        var tBg = new SolidColorBrush(Color.FromArgb(235, 15, 23, 42));
        tBg.Freeze();
        TooltipBg = tBg;

        var tBorder = new SolidColorBrush(Color.FromArgb(180, 56, 189, 248));
        tBorder.Freeze();
        TooltipBorder = tBorder;
    }

    public LiveLineChart()
    {
        IsHitTestVisible = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!EnableInteraction || !ShowGrid) return;
        _hoverPoint = e.GetPosition(this);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverPoint.HasValue)
        {
            _hoverPoint = null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (!EnableInteraction || !ShowGrid) return;
        _zoomFactor = e.Delta > 0
            ? Math.Min(6.0, _zoomFactor * 1.25)
            : Math.Max(1.0, _zoomFactor / 1.25);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount == 2 && _zoomFactor > 1.0)
        {
            _zoomFactor = 1.0;
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 4 || h <= 4) return;

        // Transparent hit-test surface
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        double padTop = 6;
        double padBottom = 6;
        double plotH = Math.Max(4, h - padTop - padBottom);

        var primary = SliceForZoom(Values, _zoomFactor);
        var secondary = SliceForZoom(SecondaryValues, _zoomFactor);

        double min = MinValue;
        double max = MaxValue;

        if (AutoScale)
        {
            double observedMax = 1.0;
            if (primary is { Count: > 0 })
                for (int i = 0; i < primary.Count; i++)
                    if (double.IsFinite(primary[i]) && primary[i] > observedMax) observedMax = primary[i];
            if (secondary is { Count: > 0 })
                for (int i = 0; i < secondary.Count; i++)
                    if (double.IsFinite(secondary[i]) && secondary[i] > observedMax) observedMax = secondary[i];
            min = 0;
            max = observedMax * 1.15;
        }

        double range = Math.Max(0.0001, max - min);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        if (ShowGrid)
        {
            for (int g = 0; g <= 3; g++)
            {
                double y = padTop + (plotH * g / 3.0);
                dc.DrawLine(GridPen, new Point(0, y), new Point(w, y));
            }

            var labelBrush = new SolidColorBrush(Color.FromArgb(160, 148, 163, 184));
            labelBrush.Freeze();
            string maxLabel = max >= 100 ? $"{max:F0}{UnitSuffix}" : $"{max:F1}{UnitSuffix}";
            if (_zoomFactor > 1.05) maxLabel += $"  ({_zoomFactor:F1}x zoom)";
            var ft = new FormattedText(maxLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                LabelTypeface, 10, labelBrush, dpi);
            dc.DrawText(ft, new Point(4, padTop + 1));
        }

        if (secondary is { Count: >= 2 })
            DrawSeries(dc, secondary, SecondaryLineBrush, w, padTop, plotH, min, range, fillAlpha: 28);

        if (primary is { Count: >= 2 })
            DrawSeries(dc, primary, LineBrush, w, padTop, plotH, min, range, fillAlpha: 45);

        if (EnableInteraction && ShowGrid && _hoverPoint is Point hp && primary is { Count: >= 2 })
        {
            double ratio = Math.Clamp(hp.X / w, 0, 1);
            int idx = Math.Clamp((int)Math.Round(ratio * (primary.Count - 1)), 0, primary.Count - 1);
            double x = idx * (w / Math.Max(1, primary.Count - 1));
            dc.DrawLine(CrosshairPen, new Point(x, padTop), new Point(x, padTop + plotH));

            double val1 = primary[idx];
            string tip = $"{val1:F1}{UnitSuffix}";
            if (secondary is { Count: > 0 } && idx < secondary.Count)
                tip += $"  |  {secondary[idx]:F1}{UnitSuffix}";

            var ft = new FormattedText(tip, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                LabelTypeface, 11, Brushes.White, dpi);
            double boxW = ft.Width + 14;
            double boxH = ft.Height + 8;
            double boxX = Math.Clamp(x + 8, 4, Math.Max(4, w - boxW - 4));
            double boxY = Math.Clamp(hp.Y - boxH - 6, 4, Math.Max(4, h - boxH - 4));

            var pen = new Pen(TooltipBorder, 1);
            pen.Freeze();
            dc.DrawRoundedRectangle(TooltipBg, pen, new Rect(boxX, boxY, boxW, boxH), 5, 5);
            dc.DrawText(ft, new Point(boxX + 7, boxY + 4));
        }
    }

    private static IReadOnlyList<double>? SliceForZoom(IReadOnlyList<double>? source, double zoom)
    {
        if (source is null || source.Count == 0 || zoom <= 1.05) return source;
        int take = Math.Max(4, (int)Math.Round(source.Count / zoom));
        int skip = Math.Max(0, source.Count - take);
        var slice = new double[take];
        for (int i = 0; i < take; i++) slice[i] = source[skip + i];
        return slice;
    }

    private static void DrawSeries(
        DrawingContext dc,
        IReadOnlyList<double> values,
        Brush brush,
        double width,
        double padTop,
        double plotH,
        double min,
        double range,
        byte fillAlpha)
    {
        int n = values.Count;
        double stepX = width / Math.Max(1, n - 1);

        var lineGeo = new StreamGeometry();
        var fillGeo = new StreamGeometry();

        using (var lineCtx = lineGeo.Open())
        using (var fillCtx = fillGeo.Open())
        {
            double v0 = double.IsFinite(values[0]) ? values[0] : min;
            double firstY = padTop + plotH * (1.0 - Math.Clamp((v0 - min) / range, 0, 1));
            lineCtx.BeginFigure(new Point(0, firstY), false, false);
            fillCtx.BeginFigure(new Point(0, padTop + plotH), true, true);
            fillCtx.LineTo(new Point(0, firstY), false, false);

            for (int i = 1; i < n; i++)
            {
                double x = i * stepX;
                double vi = double.IsFinite(values[i]) ? values[i] : min;
                double norm = Math.Clamp((vi - min) / range, 0, 1);
                double y = padTop + plotH * (1.0 - norm);
                var pt = new Point(x, y);
                lineCtx.LineTo(pt, true, true);
                fillCtx.LineTo(pt, false, false);
            }

            fillCtx.LineTo(new Point((n - 1) * stepX, padTop + plotH), false, false);
        }

        lineGeo.Freeze();
        fillGeo.Freeze();

        Color baseColor = brush is SolidColorBrush scb ? scb.Color : Colors.DodgerBlue;
        var fillBrush = new LinearGradientBrush(
            Color.FromArgb(fillAlpha, baseColor.R, baseColor.G, baseColor.B),
            Color.FromArgb(0, baseColor.R, baseColor.G, baseColor.B),
            90);
        fillBrush.Freeze();

        var pen = new Pen(brush, 1.8)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        pen.Freeze();

        dc.DrawGeometry(fillBrush, null, fillGeo);
        dc.DrawGeometry(null, pen, lineGeo);
    }
}
