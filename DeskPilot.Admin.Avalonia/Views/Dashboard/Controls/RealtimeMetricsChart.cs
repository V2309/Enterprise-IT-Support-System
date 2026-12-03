using System;
using System.Collections.Generic;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Controls;

/// <summary>
/// Custom high-DPI vector real-time multi-line chart (CPU, RAM, Disk)
/// with smooth Catmull-Rom curves, translucent area gradients, live pulsing
/// tip beacons, slide-in animation on new samples, and interactive crosshair tooltip.
/// </summary>
public class RealtimeMetricsChart : Control
{
    private const int MaxVisibleSlots = 30;
    private const double PadLeft = 40;
    private const double PadRight = 18;
    private const double PadTop = 16;
    private const double PadBottom = 26;

    // Palette (DeskPilot Modern UI v4)
    private static readonly Color CpuColor = Color.Parse("#2563EB");
    private static readonly Color RamColor = Color.Parse("#7C3AED");
    private static readonly Color DiskColor = Color.Parse("#10B981");
    private static readonly Color GridLineColor = Color.Parse("#E2E8F0");
    private static readonly Color ThresholdColor = Color.Parse("#FCA5A5");
    private static readonly Color AxisTextColor = Color.Parse("#94A3B8");

    private static readonly Pen GridPen = new(new SolidColorBrush(GridLineColor), 1, new DashStyle(new[] { 3.0, 4.0 }, 0));
    private static readonly Pen ThresholdPen = new(new SolidColorBrush(ThresholdColor), 1, new DashStyle(new[] { 5.0, 4.0 }, 0));
    private static readonly Pen CrosshairPen = new(new SolidColorBrush(Color.Parse("#94A3B8")), 1, new DashStyle(new[] { 3.0, 3.0 }, 0));
    private static readonly Pen CpuPen = new(new SolidColorBrush(CpuColor), 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly Pen RamPen = new(new SolidColorBrush(RamColor), 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly Pen DiskPen = new(new SolidColorBrush(DiskColor), 2.0, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly IBrush AxisTextBrush = new SolidColorBrush(AxisTextColor);
    private static readonly IBrush ThresholdTextBrush = new SolidColorBrush(Color.Parse("#EF4444"));
    private static readonly Typeface LabelTypeface = new("Inter, Segoe UI, sans-serif");
    private static readonly Typeface BoldTypeface = new("Inter, Segoe UI, sans-serif", FontStyle.Normal, FontWeight.SemiBold);

    private readonly DispatcherTimer _animTimer;
    private List<MetricPoint> _points = new();
    private DateTime _lastTimestamp = DateTime.MinValue;

    // Smooth animation state
    private double _slideOffset; // 1.0 -> 0.0 when a new point arrives
    private double _pulsePhase;  // continuous 0..2PI for live beacon pulse
    private int _hoveredIndex = -1;
    private Point? _pointerPos;

    public bool ShowCpu { get; set; } = true;
    public bool ShowRam { get; set; } = true;
    public bool ShowDisk { get; set; } = true;

    public RealtimeMetricsChart()
    {
        ClipToBounds = true;

        _animTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(33) // ~30fps smooth pulse + slide
        };
        _animTimer.Tick += (_, _) =>
        {
            _pulsePhase = (_pulsePhase + 0.14) % (Math.PI * 2);

            if (_slideOffset > 0.001)
            {
                _slideOffset *= 0.78; // smooth ease-out deceleration
                if (_slideOffset < 0.01) _slideOffset = 0;
            }

            InvalidateVisual();
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _animTimer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _animTimer.Stop();
    }

    public void UpdatePoints(IReadOnlyList<MetricPoint> history)
    {
        var slice = history.Count > MaxVisibleSlots
            ? new List<MetricPoint>(history.Count - (history.Count - MaxVisibleSlots))
            : new List<MetricPoint>(history.Count);

        int start = Math.Max(0, history.Count - MaxVisibleSlots);
        for (int i = start; i < history.Count; i++)
        {
            slice.Add(history[i]);
        }

        if (slice.Count > 0)
        {
            var newestTs = slice[^1].Timestamp;
            if (_lastTimestamp != DateTime.MinValue && newestTs > _lastTimestamp)
            {
                // Trigger smooth horizontal slide-in for the new sample
                _slideOffset = 1.0;
            }
            _lastTimestamp = newestTs;
        }

        _points = slice;
        InvalidateVisual();
    }

    public void RefreshSeriesVisibility() => InvalidateVisual();

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        _pointerPos = e.GetPosition(this);
        UpdateHoveredIndex();
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _pointerPos = null;
        _hoveredIndex = -1;
        InvalidateVisual();
    }

    private void UpdateHoveredIndex()
    {
        if (_pointerPos == null || _points.Count == 0)
        {
            _hoveredIndex = -1;
            return;
        }

        double plotW = Math.Max(1, Bounds.Width - PadLeft - PadRight);
        double mx = _pointerPos.Value.X;
        if (mx < PadLeft - 8 || mx > Bounds.Width - PadRight + 8)
        {
            _hoveredIndex = -1;
            return;
        }

        int count = _points.Count;
        if (count == 1)
        {
            _hoveredIndex = 0;
            return;
        }

        double stepX = plotW / (MaxVisibleSlots - 1);
        double rightEdge = PadLeft + plotW;
        int bestIdx = -1;
        double bestDist = double.MaxValue;

        for (int i = 0; i < count; i++)
        {
            double x = rightEdge - (count - 1 - i) * stepX;
            double dist = Math.Abs(mx - x);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIdx = i;
            }
        }

        _hoveredIndex = bestDist <= Math.Max(20, stepX) ? bestIdx : -1;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width < 80 || height < 60) return;

        double plotW = width - PadLeft - PadRight;
        double plotH = height - PadTop - PadBottom;
        if (plotW <= 0 || plotH <= 0) return;

        // 1. Horizontal Gridlines + Y-axis labels (0, 25, 50, 75, 100%)
        for (int pct = 0; pct <= 100; pct += 25)
        {
            double y = PadTop + plotH * (1.0 - pct / 100.0);
            context.DrawLine(GridPen, new Point(PadLeft, y), new Point(PadLeft + plotW, y));

            var label = CreateText($"{pct}%", 10, AxisTextBrush, LabelTypeface);
            context.DrawText(label, new Point(PadLeft - label.Width - 8, y - label.Height / 2));
        }

        // 2. Warning Threshold Line (85%)
        double y85 = PadTop + plotH * (1.0 - 0.85);
        context.DrawLine(ThresholdPen, new Point(PadLeft, y85), new Point(PadLeft + plotW, y85));
        var warnLbl = CreateText("85%", 9.5, ThresholdTextBrush, BoldTypeface);
        context.DrawText(warnLbl, new Point(PadLeft + plotW - warnLbl.Width - 2, y85 - warnLbl.Height - 2));

        if (_points.Count == 0)
        {
            var emptyText = CreateText("Đang chờ dữ liệu heartbeat thời gian thực...", 12, AxisTextBrush, LabelTypeface);
            context.DrawText(emptyText, new Point(PadLeft + (plotW - emptyText.Width) / 2, PadTop + (plotH - emptyText.Height) / 2));
            return;
        }

        int count = _points.Count;
        double stepX = plotW / (MaxVisibleSlots - 1);
        double rightEdge = PadLeft + plotW;
        double animShiftX = _slideOffset * stepX;

        // Compute screen points per series (anchored to right edge like Task Manager / Grafana)
        var cpuPts = new List<Point>(count);
        var ramPts = new List<Point>(count);
        var diskPts = new List<Point>(count);

        for (int i = 0; i < count; i++)
        {
            double x = rightEdge - (count - 1 - i) * stepX + animShiftX;
            cpuPts.Add(new Point(x, ValueToY(_points[i].CpuUsagePercent, plotH)));
            ramPts.Add(new Point(x, ValueToY(_points[i].RamUsagePercent, plotH)));
            diskPts.Add(new Point(x, ValueToY(_points[i].DiskUsagePercent, plotH)));
        }

        // 3. Draw clipped series (area fill + smooth curve + live pulsing beacon)
        using (context.PushClip(new Rect(PadLeft, PadTop - 6, plotW + 10, plotH + 12)))
        {
            if (ShowDisk) DrawSeries(context, diskPts, DiskColor, DiskPen, PadTop + plotH, 0.12);
            if (ShowRam) DrawSeries(context, ramPts, RamColor, RamPen, PadTop + plotH, 0.15);
            if (ShowCpu) DrawSeries(context, cpuPts, CpuColor, CpuPen, PadTop + plotH, 0.16);
        }

        // 4. X-axis time labels (first, middle, latest)
        DrawTimeLabel(context, _points[0].TimeLabel, Math.Max(PadLeft, cpuPts[0].X), PadTop + plotH + 7, alignRight: false);
        if (count >= 6)
        {
            int mid = count / 2;
            DrawTimeLabel(context, _points[mid].TimeLabel, cpuPts[mid].X, PadTop + plotH + 7, alignCenter: true);
        }
        DrawTimeLabel(context, _points[^1].TimeLabel, rightEdge, PadTop + plotH + 7, alignRight: true);

        // 5. Interactive Hover Crosshair & Tooltip
        if (_hoveredIndex >= 0 && _hoveredIndex < count)
        {
            double hx = Math.Clamp(cpuPts[_hoveredIndex].X, PadLeft, rightEdge);
            context.DrawLine(CrosshairPen, new Point(hx, PadTop), new Point(hx, PadTop + plotH));

            if (ShowDisk) DrawHoverDot(context, diskPts[_hoveredIndex], DiskColor);
            if (ShowRam) DrawHoverDot(context, ramPts[_hoveredIndex], RamColor);
            if (ShowCpu) DrawHoverDot(context, cpuPts[_hoveredIndex], CpuColor);

            DrawTooltip(context, _points[_hoveredIndex], hx, plotW);
        }
    }

    private void DrawSeries(DrawingContext ctx, List<Point> pts, Color color, Pen pen, double bottomY, double fillOpacity)
    {
        if (pts.Count == 0) return;

        if (pts.Count == 1)
        {
            DrawLiveBeacon(ctx, pts[0], color);
            return;
        }

        var lineGeo = BuildSmoothPath(pts, closeToBottom: false, bottomY: bottomY);
        var areaGeo = BuildSmoothPath(pts, closeToBottom: true, bottomY: bottomY);

        var fillBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.FromArgb((byte)(fillOpacity * 255), color.R, color.G, color.B), 0.0),
                new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1.0)
            }
        };

        ctx.DrawGeometry(fillBrush, null, areaGeo);
        ctx.DrawGeometry(null, pen, lineGeo);

        // Pulsing live dot at the newest point
        DrawLiveBeacon(ctx, pts[^1], color);
    }

    private void DrawLiveBeacon(DrawingContext ctx, Point tip, Color color)
    {
        double pulse = (Math.Sin(_pulsePhase) + 1.0) / 2.0; // 0..1
        double haloRadius = 4.5 + pulse * 4.5;
        byte haloAlpha = (byte)(90 * (1.0 - pulse * 0.7));

        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(haloAlpha, color.R, color.G, color.B)), null, tip, haloRadius, haloRadius);
        ctx.DrawEllipse(Brushes.White, null, tip, 4.2, 4.2);
        ctx.DrawEllipse(new SolidColorBrush(color), null, tip, 2.8, 2.8);
    }

    private static void DrawHoverDot(DrawingContext ctx, Point pt, Color color)
    {
        ctx.DrawEllipse(Brushes.White, null, pt, 5.2, 5.2);
        ctx.DrawEllipse(new SolidColorBrush(color), null, pt, 3.4, 3.4);
    }

    private static void DrawTooltip(DrawingContext ctx, MetricPoint pt, double hx, double plotW)
    {
        const double boxW = 148;
        const double boxH = 82;

        double bx = hx + 12;
        if (bx + boxW > PadLeft + plotW)
            bx = hx - boxW - 12;
        double by = PadTop + 6;

        var rect = new RoundedRect(new Rect(bx, by, boxW, boxH), 9);
        ctx.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(238, 15, 23, 42)),
            new Pen(new SolidColorBrush(Color.Parse("#334155")), 1),
            rect);

        var timeTxt = CreateText($"⏱ {pt.TimeLabel}", 10.5, new SolidColorBrush(Color.Parse("#94A3B8")), BoldTypeface);
        ctx.DrawText(timeTxt, new Point(bx + 10, by + 7));

        DrawTooltipRow(ctx, bx + 10, by + 26, CpuColor, "CPU", $"{pt.CpuUsagePercent:0.0}%");
        DrawTooltipRow(ctx, bx + 10, by + 44, RamColor, "RAM", $"{pt.RamUsagePercent:0.0}%");
        DrawTooltipRow(ctx, bx + 10, by + 62, DiskColor, "Ổ C", $"{pt.DiskUsagePercent:0.0}%");
    }

    private static void DrawTooltipRow(DrawingContext ctx, double x, double y, Color dotColor, string label, string value)
    {
        ctx.DrawEllipse(new SolidColorBrush(dotColor), null, new Point(x + 3.5, y + 6.5), 3.5, 3.5);
        var lbl = CreateText(label, 11, new SolidColorBrush(Color.Parse("#CBD5E1")), LabelTypeface);
        ctx.DrawText(lbl, new Point(x + 12, y));

        var val = CreateText(value, 11, Brushes.White, BoldTypeface);
        ctx.DrawText(val, new Point(x + 128 - val.Width, y));
    }

    private static StreamGeometry BuildSmoothPath(List<Point> pts, bool closeToBottom, double bottomY)
    {
        var geo = new StreamGeometry();
        using var g = geo.Open();

        g.BeginFigure(pts[0], isFilled: closeToBottom);

        for (int i = 0; i < pts.Count - 1; i++)
        {
            Point p0 = i > 0 ? pts[i - 1] : pts[i];
            Point p1 = pts[i];
            Point p2 = pts[i + 1];
            Point p3 = i + 2 < pts.Count ? pts[i + 2] : p2;

            // Catmull-Rom to cubic Bezier control points (tension = 0.25 for crisp non-overshooting curves)
            const double t = 0.22;
            var cp1 = new Point(
                p1.X + (p2.X - p0.X) * t,
                Math.Clamp(p1.Y + (p2.Y - p0.Y) * t, PadTop, bottomY));
            var cp2 = new Point(
                p2.X - (p3.X - p1.X) * t,
                Math.Clamp(p2.Y - (p3.Y - p1.Y) * t, PadTop, bottomY));

            g.CubicBezierTo(cp1, cp2, p2);
        }

        if (closeToBottom)
        {
            g.LineTo(new Point(pts[^1].X, bottomY));
            g.LineTo(new Point(pts[0].X, bottomY));
            g.EndFigure(true);
        }
        else
        {
            g.EndFigure(false);
        }

        return geo;
    }

    private static double ValueToY(double percent, double plotH)
    {
        double clamped = Math.Clamp(percent, 0, 100);
        return PadTop + plotH * (1.0 - clamped / 100.0);
    }

    private static void DrawTimeLabel(DrawingContext ctx, string text, double x, double y, bool alignRight = false, bool alignCenter = false)
    {
        var ft = CreateText(text, 10, AxisTextBrush, LabelTypeface);
        double tx = x;
        if (alignRight) tx = x - ft.Width;
        else if (alignCenter) tx = x - ft.Width / 2;
        ctx.DrawText(ft, new Point(tx, y));
    }

    private static FormattedText CreateText(string text, double size, IBrush brush, Typeface typeface)
    {
        return new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            size,
            brush);
    }
}
