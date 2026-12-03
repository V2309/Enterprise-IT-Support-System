using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Controls;

public sealed record DonutSegment(string Label, double Value, string ColorHex);

/// <summary>
/// High-DPI vector Donut Chart with interactive hover expansion,
/// dynamic center readout (total or hovered slice %), and clean empty state.
/// </summary>
public class DonutChartControl : Control
{
    private static readonly Typeface LabelTypeface = new("Inter, Segoe UI, sans-serif");
    private static readonly Typeface BoldTypeface = new("Inter, Segoe UI, sans-serif", FontStyle.Normal, FontWeight.Bold);
    private static readonly Typeface SemiBoldTypeface = new("Inter, Segoe UI, sans-serif", FontStyle.Normal, FontWeight.SemiBold);
    private static readonly IBrush TrackBrush = new SolidColorBrush(Color.Parse("#F1F5F9"));
    private static readonly IBrush PrimaryTextBrush = new SolidColorBrush(Color.Parse("#0F172A"));
    private static readonly IBrush MutedTextBrush = new SolidColorBrush(Color.Parse("#64748B"));

    private List<DonutSegment> _segments = new();
    private string _centerSubtitle = "Thiết bị";
    private int _hoveredIndex = -1;

    private readonly List<(double StartDeg, double SweepDeg)> _arcAngles = new();

    public DonutChartControl()
    {
        ClipToBounds = false;
    }

    public void UpdateData(IReadOnlyList<DonutSegment> segments, string centerSubtitle = "Thiết bị")
    {
        _segments = segments.Where(s => s.Value > 0).ToList();
        _centerSubtitle = centerSubtitle;
        _hoveredIndex = -1;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        int nextHover = HitTestSegment(pos);
        if (nextHover != _hoveredIndex)
        {
            _hoveredIndex = nextHover;
            Cursor = _hoveredIndex >= 0 ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoveredIndex != -1)
        {
            _hoveredIndex = -1;
            Cursor = Cursor.Default;
            InvalidateVisual();
        }
    }

    private int HitTestSegment(Point p)
    {
        if (_segments.Count == 0 || _arcAngles.Count != _segments.Count) return -1;

        double size = Math.Min(Bounds.Width, Bounds.Height);
        double outerR = Math.Max(20, (size / 2.0) - 8);
        double thickness = Math.Clamp(outerR * 0.30, 14, 24);
        double innerR = outerR - thickness;
        var center = new Point(Bounds.Width / 2.0, Bounds.Height / 2.0);

        double dx = p.X - center.X;
        double dy = p.Y - center.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < innerR - 4 || dist > outerR + 6) return -1;

        // Angle in degrees starting from top (-90 deg), clockwise 0..360
        double deg = (Math.Atan2(dy, dx) * 180.0 / Math.PI) + 90.0;
        if (deg < 0) deg += 360.0;

        for (int i = 0; i < _arcAngles.Count; i++)
        {
            var (start, sweep) = _arcAngles[i];
            if (deg >= start && deg <= start + sweep)
            {
                return i;
            }
        }
        return -1;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double width = Bounds.Width;
        double height = Bounds.Height;
        double size = Math.Min(width, height);
        if (size < 60) return;

        var center = new Point(width / 2.0, height / 2.0);
        double outerR = (size / 2.0) - 8;
        double thickness = Math.Clamp(outerR * 0.30, 14, 24);
        double midR = outerR - (thickness / 2.0);

        _arcAngles.Clear();
        double total = _segments.Sum(s => s.Value);

        if (total <= 0)
        {
            // Empty ring
            context.DrawEllipse(null, new Pen(TrackBrush, thickness), center, midR, midR);
            DrawCenterText(context, center, "0", _centerSubtitle, PrimaryTextBrush);
            return;
        }

        // Background subtle track
        context.DrawEllipse(null, new Pen(TrackBrush, thickness), center, midR, midR);

        double currentDeg = 0;
        double gapDeg = _segments.Count > 1 ? 2.5 : 0;

        for (int i = 0; i < _segments.Count; i++)
        {
            var seg = _segments[i];
            double rawSweep = (seg.Value / total) * 360.0;
            double sweep = Math.Max(1.0, rawSweep - gapDeg);
            _arcAngles.Add((currentDeg, rawSweep));

            bool isHovered = i == _hoveredIndex;
            double drawR = isHovered ? midR + 2.5 : midR;
            double drawThickness = isHovered ? thickness + 3.0 : thickness;
            var color = Color.Parse(seg.ColorHex);
            var pen = new Pen(new SolidColorBrush(color), drawThickness, lineCap: PenLineCap.Flat);

            if (sweep >= 359.5)
            {
                context.DrawEllipse(null, pen, center, drawR, drawR);
            }
            else
            {
                var geo = BuildArcGeometry(center, drawR, currentDeg - 90.0 + (gapDeg / 2.0), sweep);
                context.DrawGeometry(null, pen, geo);
            }

            currentDeg += rawSweep;
        }

        if (_hoveredIndex >= 0 && _hoveredIndex < _segments.Count)
        {
            var hovered = _segments[_hoveredIndex];
            double pct = (hovered.Value / total) * 100.0;
            DrawCenterText(
                context,
                center,
                $"{hovered.Value:0}",
                $"{hovered.Label} ({pct:0.#}%)",
                new SolidColorBrush(Color.Parse(hovered.ColorHex)),
                subFontSize: 10);
        }
        else
        {
            DrawCenterText(context, center, $"{total:0}", _centerSubtitle, PrimaryTextBrush);
        }
    }

    private static StreamGeometry BuildArcGeometry(Point center, double radius, double startAngleDeg, double sweepAngleDeg)
    {
        double startRad = startAngleDeg * Math.PI / 180.0;
        double endRad = (startAngleDeg + sweepAngleDeg) * Math.PI / 180.0;

        var startPt = new Point(center.X + radius * Math.Cos(startRad), center.Y + radius * Math.Sin(startRad));
        var endPt = new Point(center.X + radius * Math.Cos(endRad), center.Y + radius * Math.Sin(endRad));

        var geo = new StreamGeometry();
        using var g = geo.Open();
        g.BeginFigure(startPt, isFilled: false);
        g.ArcTo(
            endPt,
            new Size(radius, radius),
            rotationAngle: 0,
            isLargeArc: sweepAngleDeg > 180.0,
            sweepDirection: SweepDirection.Clockwise);
        g.EndFigure(false);
        return geo;
    }

    private static void DrawCenterText(
        DrawingContext ctx,
        Point center,
        string mainText,
        string subText,
        IBrush mainBrush,
        double subFontSize = 11)
    {
        var mainFt = new FormattedText(mainText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldTypeface, 22, mainBrush);
        var subFt = new FormattedText(subText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, SemiBoldTypeface, subFontSize, MutedTextBrush);

        double totalH = mainFt.Height + subFt.Height - 2;
        double topY = center.Y - totalH / 2.0;

        ctx.DrawText(mainFt, new Point(center.X - mainFt.Width / 2.0, topY));
        ctx.DrawText(subFt, new Point(center.X - subFt.Width / 2.0, topY + mainFt.Height - 2));
    }
}
