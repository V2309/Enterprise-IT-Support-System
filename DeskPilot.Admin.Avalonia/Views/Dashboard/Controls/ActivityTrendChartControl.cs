using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Controls;

public sealed record ActivityTrendPoint(
    string DateLabel,
    int TicketCount,
    int ActionCount,
    int BorrowCount);

/// <summary>
/// High-DPI vector 7-day IT Operations Activity Trend Chart
/// (Tickets, Remote Commands, Device Borrows) with smooth curves,
/// translucent gradients, data markers, and interactive crosshair tooltip.
/// </summary>
public class ActivityTrendChartControl : Control
{
    private const double PadLeft = 34;
    private const double PadRight = 18;
    private const double PadTop = 18;
    private const double PadBottom = 28;

    private static readonly Color TicketColor = Color.Parse("#F59E0B");
    private static readonly Color ActionColor = Color.Parse("#2563EB");
    private static readonly Color BorrowColor = Color.Parse("#7C3AED");

    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#E2E8F0")), 1, new DashStyle(new[] { 3.0, 4.0 }, 0));
    private static readonly Pen CrosshairPen = new(new SolidColorBrush(Color.Parse("#94A3B8")), 1, new DashStyle(new[] { 3.0, 3.0 }, 0));
    private static readonly Pen TicketPen = new(new SolidColorBrush(TicketColor), 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly Pen ActionPen = new(new SolidColorBrush(ActionColor), 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    private static readonly Pen BorrowPen = new(new SolidColorBrush(BorrowColor), 2.2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    private static readonly IBrush AxisBrush = new SolidColorBrush(Color.Parse("#94A3B8"));
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#64748B"));
    private static readonly Typeface LabelTypeface = new("Inter, Segoe UI, sans-serif");
    private static readonly Typeface BoldTypeface = new("Inter, Segoe UI, sans-serif", FontStyle.Normal, FontWeight.SemiBold);

    private List<ActivityTrendPoint> _points = new();
    private int _hoveredIndex = -1;

    public bool ShowTickets { get; set; } = true;
    public bool ShowActions { get; set; } = true;
    public bool ShowBorrows { get; set; } = true;

    public ActivityTrendChartControl()
    {
        ClipToBounds = true;
    }

    public void UpdateData(IReadOnlyList<ActivityTrendPoint> points)
    {
        _points = points.ToList();
        InvalidateVisual();
    }

    public void RefreshSeriesVisibility() => InvalidateVisual();

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_points.Count == 0) return;

        var pos = e.GetPosition(this);
        double plotW = Math.Max(1, Bounds.Width - PadLeft - PadRight);

        if (pos.X < PadLeft - 10 || pos.X > Bounds.Width - PadRight + 10)
        {
            if (_hoveredIndex != -1)
            {
                _hoveredIndex = -1;
                InvalidateVisual();
            }
            return;
        }

        int bestIdx = 0;
        double bestDist = double.MaxValue;
        double stepX = _points.Count > 1 ? plotW / (_points.Count - 1) : 0;

        for (int i = 0; i < _points.Count; i++)
        {
            double x = PadLeft + i * stepX;
            double dist = Math.Abs(pos.X - x);
            if (dist < bestDist)
            {
                bestDist = dist;
                bestIdx = i;
            }
        }

        if (bestIdx != _hoveredIndex)
        {
            _hoveredIndex = bestIdx;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width < 100 || height < 80) return;

        double plotW = width - PadLeft - PadRight;
        double plotH = height - PadTop - PadBottom;
        if (plotW <= 0 || plotH <= 0) return;

        if (_points.Count == 0)
        {
            var empty = CreateText("Chưa có dữ liệu hoạt động 7 ngày gần nhất", 11.5, AxisBrush, LabelTypeface);
            context.DrawText(empty, new Point(PadLeft + (plotW - empty.Width) / 2, PadTop + (plotH - empty.Height) / 2));
            return;
        }

        int rawMax = 0;
        foreach (var p in _points)
        {
            if (ShowTickets) rawMax = Math.Max(rawMax, p.TicketCount);
            if (ShowActions) rawMax = Math.Max(rawMax, p.ActionCount);
            if (ShowBorrows) rawMax = Math.Max(rawMax, p.BorrowCount);
        }

        int step = Math.Max(1, (int)Math.Ceiling(Math.Max(4, rawMax) / 4.0));
        double yMax = step * 4.0;

        // 1. Horizontal gridlines + Y labels
        for (int i = 0; i <= 4; i++)
        {
            int val = i * step;
            double y = PadTop + plotH * (1.0 - (val / yMax));
            context.DrawLine(GridPen, new Point(PadLeft, y), new Point(PadLeft + plotW, y));

            var lbl = CreateText($"{val}", 9.5, AxisBrush, LabelTypeface);
            context.DrawText(lbl, new Point(PadLeft - lbl.Width - 7, y - lbl.Height / 2));
        }

        // 2. Compute screen coordinates
        int count = _points.Count;
        double stepX = count > 1 ? plotW / (count - 1) : 0;

        var ticketPts = new List<Point>(count);
        var actionPts = new List<Point>(count);
        var borrowPts = new List<Point>(count);

        for (int i = 0; i < count; i++)
        {
            double x = PadLeft + i * stepX;
            ticketPts.Add(new Point(x, ValueToY(_points[i].TicketCount, yMax, plotH)));
            actionPts.Add(new Point(x, ValueToY(_points[i].ActionCount, yMax, plotH)));
            borrowPts.Add(new Point(x, ValueToY(_points[i].BorrowCount, yMax, plotH)));
        }

        // 3. Draw smooth area + line series
        double bottomY = PadTop + plotH;
        if (ShowBorrows) DrawSeries(context, borrowPts, BorrowColor, BorrowPen, bottomY, 0.13);
        if (ShowTickets) DrawSeries(context, ticketPts, TicketColor, TicketPen, bottomY, 0.14);
        if (ShowActions) DrawSeries(context, actionPts, ActionColor, ActionPen, bottomY, 0.16);

        // 4. X-axis date labels
        for (int i = 0; i < count; i++)
        {
            double x = PadLeft + i * stepX;
            bool isHovered = i == _hoveredIndex;
            var txt = CreateText(
                _points[i].DateLabel,
                10,
                isHovered ? new SolidColorBrush(Color.Parse("#0F172A")) : LabelBrush,
                isHovered ? BoldTypeface : LabelTypeface);
            double tx = Math.Clamp(x - txt.Width / 2.0, PadLeft - 4, PadLeft + plotW - txt.Width + 4);
            context.DrawText(txt, new Point(tx, bottomY + 8));
        }

        // 5. Hover crosshair + dots + tooltip
        if (_hoveredIndex >= 0 && _hoveredIndex < count)
        {
            double hx = PadLeft + _hoveredIndex * stepX;
            context.DrawLine(CrosshairPen, new Point(hx, PadTop), new Point(hx, bottomY));

            if (ShowBorrows) DrawHoverDot(context, borrowPts[_hoveredIndex], BorrowColor);
            if (ShowTickets) DrawHoverDot(context, ticketPts[_hoveredIndex], TicketColor);
            if (ShowActions) DrawHoverDot(context, actionPts[_hoveredIndex], ActionColor);

            DrawTooltip(context, _points[_hoveredIndex], hx, plotW);
        }
    }

    private static void DrawSeries(DrawingContext ctx, List<Point> pts, Color color, Pen pen, double bottomY, double fillOpacity)
    {
        if (pts.Count == 0) return;

        if (pts.Count > 1)
        {
            var lineGeo = BuildSmoothPath(pts, closeToBottom: false, bottomY);
            var areaGeo = BuildSmoothPath(pts, closeToBottom: true, bottomY);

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
        }

        var dotBrush = new SolidColorBrush(color);
        foreach (var pt in pts)
        {
            ctx.DrawEllipse(Brushes.White, null, pt, 3.6, 3.6);
            ctx.DrawEllipse(dotBrush, null, pt, 2.3, 2.3);
        }
    }

    private static void DrawHoverDot(DrawingContext ctx, Point pt, Color color)
    {
        ctx.DrawEllipse(Brushes.White, null, pt, 5.5, 5.5);
        ctx.DrawEllipse(new SolidColorBrush(color), null, pt, 3.6, 3.6);
    }

    private void DrawTooltip(DrawingContext ctx, ActivityTrendPoint pt, double hx, double plotW)
    {
        const double boxW = 152;
        const double boxH = 84;

        double bx = hx + 12;
        if (bx + boxW > PadLeft + plotW) bx = hx - boxW - 12;
        double by = PadTop + 4;

        ctx.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(240, 15, 23, 42)),
            new Pen(new SolidColorBrush(Color.Parse("#334155")), 1),
            new RoundedRect(new Rect(bx, by, boxW, boxH), 9));

        var dateTxt = CreateText($"Ngày {pt.DateLabel}", 10.5, new SolidColorBrush(Color.Parse("#94A3B8")), BoldTypeface);
        ctx.DrawText(dateTxt, new Point(bx + 10, by + 7));

        DrawTooltipRow(ctx, bx + 10, by + 26, ActionColor, "Lệnh IT", $"{pt.ActionCount}");
        DrawTooltipRow(ctx, bx + 10, by + 44, TicketColor, "Phiếu sự cố", $"{pt.TicketCount}");
        DrawTooltipRow(ctx, bx + 10, by + 62, BorrowColor, "Mượn thiết bị", $"{pt.BorrowCount}");
    }

    private static void DrawTooltipRow(DrawingContext ctx, double x, double y, Color dotColor, string label, string value)
    {
        ctx.DrawEllipse(new SolidColorBrush(dotColor), null, new Point(x + 3.5, y + 6.5), 3.5, 3.5);
        var lbl = CreateText(label, 11, new SolidColorBrush(Color.Parse("#CBD5E1")), LabelTypeface);
        ctx.DrawText(lbl, new Point(x + 12, y));

        var val = CreateText(value, 11, Brushes.White, BoldTypeface);
        ctx.DrawText(val, new Point(x + 132 - val.Width, y));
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

    private static double ValueToY(double val, double yMax, double plotH)
    {
        double ratio = yMax > 0 ? Math.Clamp(val / yMax, 0, 1) : 0;
        return PadTop + plotH * (1.0 - ratio);
    }

    private static FormattedText CreateText(string text, double size, IBrush brush, Typeface typeface)
        => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush);
}
