using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Controls;

public sealed record BarChartItem(string Label, double Value, string ColorHex);

/// <summary>
/// High-DPI vector Vertical Rounded Bar Chart with dashed gridlines,
/// value callouts, smooth gradient bars, and interactive hover tooltip.
/// </summary>
public class BarChartControl : Control
{
    private const double PadLeft = 30;
    private const double PadRight = 12;
    private const double PadTop = 22;
    private const double PadBottom = 30;

    private static readonly Typeface LabelTypeface = new("Inter, Segoe UI, sans-serif");
    private static readonly Typeface BoldTypeface = new("Inter, Segoe UI, sans-serif", FontStyle.Normal, FontWeight.SemiBold);
    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#E2E8F0")), 1, new DashStyle(new[] { 3.0, 4.0 }, 0));
    private static readonly IBrush AxisBrush = new SolidColorBrush(Color.Parse("#94A3B8"));
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#475569"));
    private static readonly IBrush ValueBrush = new SolidColorBrush(Color.Parse("#0F172A"));

    private List<BarChartItem> _items = new();
    private readonly List<Rect> _barRects = new();
    private int _hoveredIndex = -1;

    public BarChartControl()
    {
        ClipToBounds = true;
    }

    public void UpdateData(IReadOnlyList<BarChartItem> items)
    {
        _items = items.ToList();
        _hoveredIndex = -1;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        int hit = -1;
        for (int i = 0; i < _barRects.Count; i++)
        {
            var r = _barRects[i].Inflate(new Thickness(6, 16, 6, 4));
            if (r.Contains(pos))
            {
                hit = i;
                break;
            }
        }

        if (hit != _hoveredIndex)
        {
            _hoveredIndex = hit;
            Cursor = hit >= 0 ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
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

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width < 80 || height < 80) return;

        double plotW = width - PadLeft - PadRight;
        double plotH = height - PadTop - PadBottom;
        if (plotW <= 0 || plotH <= 0) return;

        _barRects.Clear();

        if (_items.Count == 0)
        {
            var empty = CreateText("Chưa có dữ liệu thống kê", 11.5, AxisBrush, LabelTypeface);
            context.DrawText(empty, new Point(PadLeft + (plotW - empty.Width) / 2, PadTop + (plotH - empty.Height) / 2));
            return;
        }

        double maxVal = Math.Max(4, _items.Max(i => i.Value));
        // Round up maxVal to nice integer step
        int step = Math.Max(1, (int)Math.Ceiling(maxVal / 4.0));
        double yMax = step * 4.0;

        // 1. Horizontal gridlines & Y labels
        for (int i = 0; i <= 4; i++)
        {
            double val = i * step;
            double y = PadTop + plotH * (1.0 - (val / yMax));
            context.DrawLine(GridPen, new Point(PadLeft, y), new Point(PadLeft + plotW, y));

            var lbl = CreateText($"{val:0}", 9.5, AxisBrush, LabelTypeface);
            context.DrawText(lbl, new Point(PadLeft - lbl.Width - 6, y - lbl.Height / 2));
        }

        // 2. Bars
        int count = _items.Count;
        double slotW = plotW / count;
        double barW = Math.Clamp(slotW * 0.52, 16, 38);

        for (int i = 0; i < count; i++)
        {
            var item = _items[i];
            double centerX = PadLeft + slotW * i + slotW / 2.0;
            double barH = item.Value > 0 ? Math.Max(4, (item.Value / yMax) * plotH) : 2;
            double barX = centerX - barW / 2.0;
            double barY = PadTop + plotH - barH;

            var rect = new Rect(barX, barY, barW, barH);
            _barRects.Add(rect);

            bool isHovered = i == _hoveredIndex;
            var baseColor = Color.Parse(item.ColorHex);
            var topColor = isHovered
                ? baseColor
                : Color.FromArgb(230, baseColor.R, baseColor.G, baseColor.B);
            var bottomColor = Color.FromArgb(175, baseColor.R, baseColor.G, baseColor.B);

            var brush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops = new GradientStops
                {
                    new GradientStop(topColor, 0.0),
                    new GradientStop(bottomColor, 1.0)
                }
            };

            if (isHovered)
            {
                var glowRect = new Rect(barX - 3, PadTop, barW + 6, plotH);
                context.DrawRectangle(new SolidColorBrush(Color.FromArgb(18, baseColor.R, baseColor.G, baseColor.B)), null, new RoundedRect(glowRect, 6));
            }

            context.DrawRectangle(brush, null, new RoundedRect(rect, 6, 6, 2, 2));

            // Value above bar
            var valText = CreateText($"{item.Value:0}", 10.5, isHovered ? new SolidColorBrush(baseColor) : ValueBrush, BoldTypeface);
            context.DrawText(valText, new Point(centerX - valText.Width / 2.0, barY - valText.Height - 3));

            // X-axis label (truncate cleanly if needed)
            string shortLabel = item.Label.Length > 10 ? item.Label[..9] + "…" : item.Label;
            var xText = CreateText(shortLabel, 10, isHovered ? ValueBrush : LabelBrush, isHovered ? BoldTypeface : LabelTypeface);
            context.DrawText(xText, new Point(centerX - xText.Width / 2.0, PadTop + plotH + 7));
        }

        // 3. Hover Tooltip
        if (_hoveredIndex >= 0 && _hoveredIndex < count)
        {
            var hovered = _items[_hoveredIndex];
            var barRect = _barRects[_hoveredIndex];
            var tipText = CreateText($"{hovered.Label}: {hovered.Value:0}", 10.5, Brushes.White, BoldTypeface);

            double tipW = tipText.Width + 18;
            double tipH = 26;
            double tipX = Math.Clamp(barRect.Center.X - tipW / 2.0, PadLeft, PadLeft + plotW - tipW);
            double tipY = Math.Max(4, barRect.Top - tipH - 18);

            context.DrawRectangle(
                new SolidColorBrush(Color.FromArgb(238, 15, 23, 42)),
                new Pen(new SolidColorBrush(Color.Parse("#334155")), 1),
                new RoundedRect(new Rect(tipX, tipY, tipW, tipH), 7));

            context.DrawText(tipText, new Point(tipX + 9, tipY + (tipH - tipText.Height) / 2.0));
        }
    }

    private static FormattedText CreateText(string text, double size, IBrush brush, Typeface typeface)
    {
        return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush);
    }
}
