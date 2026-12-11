using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Controls;

/// <summary>
/// Data point for <see cref="StackedOverviewBarChartControl"/>.
/// Series1 = bottom segment (default soft gray), Series2 = middle segment (default Royal Blue),
/// Series3 = top segment (default Sky Blue).
/// </summary>
public sealed record StackedOverviewBarItem(
    string Label,
    double Series1Value,
    double Series2Value,
    double Series3Value,
    string? TooltipTitle = null);

/// <summary>
/// Modern rounded stacked column chart with subtle horizontal gridlines, Y/X axes,
/// 3 stacked rounded segments per bar, pointer-hover column highlight, and a crisp
/// floating white tooltip card with pastel metric badges.
/// </summary>
public class StackedOverviewBarChartControl : Control
{
    private const double PadRight = 14;
    private const double PadTop = 14;
    private const double PadBottom = 30;
    private const double SegmentGap = 2.5;

    private static readonly IBrush DefaultSeries1Brush = new SolidColorBrush(Color.Parse("#E5E7EB"));
    private static readonly IBrush DefaultSeries2Brush = new SolidColorBrush(Color.Parse("#2563EB"));
    private static readonly IBrush DefaultSeries3Brush = new SolidColorBrush(Color.Parse("#74B9FF"));
    private static readonly IBrush DefaultSeries2HoverBrush = new SolidColorBrush(Color.Parse("#1D4ED8"));
    private static readonly IBrush DefaultSeries3HoverBrush = new SolidColorBrush(Color.Parse("#60A5FA"));

    private static readonly Pen GridPen = new(new SolidColorBrush(Color.Parse("#EDF2F7")), 1, new DashStyle(new[] { 3.0, 4.0 }, 0));
    private static readonly Pen BaselinePen = new(new SolidColorBrush(Color.Parse("#E2E8F0")), 1);
    private static readonly IBrush AxisTextBrush = new SolidColorBrush(Color.Parse("#64748B"));
    private static readonly IBrush ActiveTextBrush = new SolidColorBrush(Color.Parse("#0F172A"));
    private static readonly IBrush TooltipLabelBrush = new SolidColorBrush(Color.Parse("#475569"));
    private static readonly IBrush HoverBackdropBrush = new SolidColorBrush(Color.FromArgb(14, 37, 99, 235));
    private static readonly IBrush EmptyStubBrush = new SolidColorBrush(Color.Parse("#F1F5F9"));

    // Pastel tooltip badge palettes (matching modern SaaS reference)
    private static readonly IBrush BadgeMintBg = new SolidColorBrush(Color.Parse("#DCFCE7"));
    private static readonly IBrush BadgeMintFg = new SolidColorBrush(Color.Parse("#15803D"));
    private static readonly IBrush BadgeAmberBg = new SolidColorBrush(Color.Parse("#FEF3C7"));
    private static readonly IBrush BadgeAmberFg = new SolidColorBrush(Color.Parse("#B45309"));
    private static readonly IBrush BadgeRoseBg = new SolidColorBrush(Color.Parse("#FEE2E2"));
    private static readonly IBrush BadgeRoseFg = new SolidColorBrush(Color.Parse("#DC2626"));

    private static readonly IBrush TooltipShadowOuter = new SolidColorBrush(Color.FromArgb(14, 15, 23, 42));
    private static readonly IBrush TooltipShadowInner = new SolidColorBrush(Color.FromArgb(24, 15, 23, 42));
    private static readonly Pen TooltipBorderPen = new(new SolidColorBrush(Color.Parse("#E2E8F0")), 1);

    private static readonly Typeface RegularTypeface = new("Inter, Segoe UI, sans-serif");
    private static readonly Typeface MediumTypeface = new("Inter, Segoe UI, sans-serif", FontStyle.Normal, FontWeight.Medium);
    private static readonly Typeface SemiBoldTypeface = new("Inter, Segoe UI, sans-serif", FontStyle.Normal, FontWeight.SemiBold);

    public static readonly StyledProperty<IEnumerable<StackedOverviewBarItem>?> ItemsProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, IEnumerable<StackedOverviewBarItem>?>(nameof(Items));

    public static readonly StyledProperty<string> Series1LabelProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, string>(nameof(Series1Label), "Khác");

    public static readonly StyledProperty<string> Series2LabelProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, string>(nameof(Series2Label), "Hoạt động");

    public static readonly StyledProperty<string> Series3LabelProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, string>(nameof(Series3Label), "Cảnh báo");

    public static readonly StyledProperty<IBrush?> Series1BrushProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, IBrush?>(nameof(Series1Brush), DefaultSeries1Brush);

    public static readonly StyledProperty<IBrush?> Series2BrushProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, IBrush?>(nameof(Series2Brush), DefaultSeries2Brush);

    public static readonly StyledProperty<IBrush?> Series3BrushProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, IBrush?>(nameof(Series3Brush), DefaultSeries3Brush);

    public static readonly StyledProperty<IBrush?> Series2HoverBrushProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, IBrush?>(nameof(Series2HoverBrush), DefaultSeries2HoverBrush);

    public static readonly StyledProperty<string> EmptyTextProperty =
        AvaloniaProperty.Register<StackedOverviewBarChartControl, string>(nameof(EmptyText), "Chưa có dữ liệu tổng quan");

    static StackedOverviewBarChartControl()
    {
        AffectsRender<StackedOverviewBarChartControl>(
            ItemsProperty,
            Series1LabelProperty,
            Series2LabelProperty,
            Series3LabelProperty,
            Series1BrushProperty,
            Series2BrushProperty,
            Series3BrushProperty,
            Series2HoverBrushProperty,
            EmptyTextProperty);
    }

    private readonly List<Rect> _columnHitRects = new();
    private readonly List<Rect> _barTopRects = new();
    private INotifyCollectionChanged? _subscribedCollection;
    private int _hoveredIndex = -1;

    public StackedOverviewBarChartControl()
    {
        ClipToBounds = true;
    }

    public IEnumerable<StackedOverviewBarItem>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    public string Series1Label
    {
        get => GetValue(Series1LabelProperty);
        set => SetValue(Series1LabelProperty, value);
    }

    public string Series2Label
    {
        get => GetValue(Series2LabelProperty);
        set => SetValue(Series2LabelProperty, value);
    }

    public string Series3Label
    {
        get => GetValue(Series3LabelProperty);
        set => SetValue(Series3LabelProperty, value);
    }

    public IBrush? Series1Brush
    {
        get => GetValue(Series1BrushProperty);
        set => SetValue(Series1BrushProperty, value);
    }

    public IBrush? Series2Brush
    {
        get => GetValue(Series2BrushProperty);
        set => SetValue(Series2BrushProperty, value);
    }

    public IBrush? Series3Brush
    {
        get => GetValue(Series3BrushProperty);
        set => SetValue(Series3BrushProperty, value);
    }

    public IBrush? Series2HoverBrush
    {
        get => GetValue(Series2HoverBrushProperty);
        set => SetValue(Series2HoverBrushProperty, value);
    }

    public string EmptyText
    {
        get => GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ItemsProperty)
        {
            DetachCollectionSubscription();
            if (change.NewValue is INotifyCollectionChanged observable)
            {
                _subscribedCollection = observable;
                _subscribedCollection.CollectionChanged += OnItemsCollectionChanged;
            }
            _hoveredIndex = -1;
            InvalidateVisual();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DetachCollectionSubscription();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_subscribedCollection == null && Items is INotifyCollectionChanged observable)
        {
            _subscribedCollection = observable;
            _subscribedCollection.CollectionChanged += OnItemsCollectionChanged;
        }
    }

    private void DetachCollectionSubscription()
    {
        if (_subscribedCollection != null)
        {
            _subscribedCollection.CollectionChanged -= OnItemsCollectionChanged;
            _subscribedCollection = null;
        }
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _hoveredIndex = -1;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var pos = e.GetPosition(this);
        int hit = -1;
        for (int i = 0; i < _columnHitRects.Count; i++)
        {
            if (_columnHitRects[i].Contains(pos))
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
        if (width < 100 || height < 90) return;

        _columnHitRects.Clear();
        _barTopRects.Clear();

        var items = Items?.ToList();
        if (items == null || items.Count == 0)
        {
            var empty = CreateText(EmptyText ?? "Chưa có dữ liệu tổng quan", 12, AxisTextBrush, RegularTypeface);
            context.DrawText(empty, new Point((width - empty.Width) / 2d, (height - empty.Height) / 2d));
            return;
        }

        double rawMax = 0d;
        foreach (var item in items)
        {
            double total = SafePositive(item.Series1Value)
                + SafePositive(item.Series2Value)
                + SafePositive(item.Series3Value);
            if (total > rawMax) rawMax = total;
        }

        const int gridSteps = 5;
        double step = ComputeNiceStep(Math.Max(5d, rawMax), gridSteps);
        double yMax = step * gridSteps;

        // Dynamically size left margin so large Y-axis numbers never clip
        var maxYLabel = CreateText(FormatAxisNumber(yMax), 10.5, AxisTextBrush, RegularTypeface);
        double padLeft = Math.Max(34d, Math.Ceiling(maxYLabel.Width) + 12d);

        double plotW = width - padLeft - PadRight;
        double plotH = height - PadTop - PadBottom;
        if (plotW <= 20 || plotH <= 20) return;

        double bottomY = PadTop + plotH;

        // 1. Horizontal gridlines & Y-axis labels
        for (int i = 0; i <= gridSteps; i++)
        {
            double val = i * step;
            double y = bottomY - (val / yMax) * plotH;
            context.DrawLine(i == 0 ? BaselinePen : GridPen, new Point(padLeft, y), new Point(padLeft + plotW, y));

            var lbl = CreateText(FormatAxisNumber(val), 10.5, AxisTextBrush, RegularTypeface);
            context.DrawText(lbl, new Point(padLeft - lbl.Width - 8, y - lbl.Height / 2d));
        }

        // 2. Stacked rounded columns
        int count = items.Count;
        double slotW = plotW / count;
        double barW = Math.Clamp(slotW * 0.56, 18d, 56d);

        IBrush s1Brush = Series1Brush ?? DefaultSeries1Brush;
        IBrush s2Brush = Series2Brush ?? DefaultSeries2Brush;
        IBrush s3Brush = Series3Brush ?? DefaultSeries3Brush;
        IBrush s2HoverBrush = Series2HoverBrush ?? DefaultSeries2HoverBrush;

        for (int i = 0; i < count; i++)
        {
            var item = items[i];
            double slotX = padLeft + i * slotW;
            double centerX = slotX + slotW / 2d;
            double barX = centerX - barW / 2d;

            // Generous hit area spanning full column slot for smooth hover
            _columnHitRects.Add(new Rect(slotX, PadTop, slotW, plotH + PadBottom));

            bool isHovered = i == _hoveredIndex;
            if (isHovered)
            {
                var glowRect = new Rect(barX - 5, PadTop, barW + 10, plotH);
                context.DrawRectangle(HoverBackdropBrush, null, new RoundedRect(glowRect, 8));
            }

            double v1 = SafePositive(item.Series1Value);
            double v2 = SafePositive(item.Series2Value);
            double v3 = SafePositive(item.Series3Value);
            double total = v1 + v2 + v3;

            var segments = new List<(double Value, IBrush Brush)>(3);
            if (v1 > 0d) segments.Add((v1, s1Brush));
            if (v2 > 0d) segments.Add((v2, isHovered ? s2HoverBrush : s2Brush));
            if (v3 > 0d) segments.Add((v3, isHovered ? DefaultSeries3HoverBrush : s3Brush));

            double topBarY = bottomY;

            if (segments.Count == 0 || total <= 0d)
            {
                var stub = new Rect(barX, bottomY - 3, barW, 3);
                context.DrawRectangle(EmptyStubBrush, null, new RoundedRect(stub, 2, 2, 0, 0));
                topBarY = bottomY - 3;
            }
            else
            {
                double totalH = Math.Max(6d, (total / yMax) * plotH);
                double gapTotal = SegmentGap * (segments.Count - 1);
                double effectiveGap = totalH > gapTotal + segments.Count * 3d ? SegmentGap : 1d;
                double availH = Math.Max(segments.Count * 2d, totalH - effectiveGap * (segments.Count - 1));

                // Compute proportional heights with a crisp minimum visible height
                double minSegH = Math.Min(5d, availH / segments.Count);
                var segHeights = new double[segments.Count];
                double sumH = 0d;

                for (int s = 0; s < segments.Count; s++)
                {
                    segHeights[s] = Math.Max(minSegH, (segments[s].Value / total) * availH);
                    sumH += segHeights[s];
                }

                if (sumH > availH && sumH > 0d)
                {
                    double scale = availH / sumH;
                    for (int s = 0; s < segHeights.Length; s++)
                    {
                        segHeights[s] *= scale;
                    }
                }

                double cursorY = bottomY;
                double topCornerR = Math.Min(8d, barW / 4d);

                for (int s = 0; s < segments.Count; s++)
                {
                    double h = segHeights[s];
                    double segTop = cursorY - h;
                    bool isTopMost = s == segments.Count - 1;
                    bool isBottomMost = s == 0;

                    double rTop = isTopMost ? Math.Min(topCornerR, h / 2d) : Math.Min(2.5, h / 2d);
                    double rBot = isBottomMost ? Math.Min(2d, h / 2d) : Math.Min(2.5, h / 2d);

                    context.DrawRectangle(
                        segments[s].Brush,
                        null,
                        new RoundedRect(new Rect(barX, segTop, barW, h), rTop, rTop, rBot, rBot));

                    topBarY = segTop;
                    cursorY = segTop - effectiveGap;
                }
            }

            _barTopRects.Add(new Rect(barX, topBarY, barW, Math.Max(1d, bottomY - topBarY)));

            // X-axis label
            string xLabel = item.Label.Length > 12 ? item.Label[..11] + "…" : item.Label;
            var xText = CreateText(
                xLabel,
                11,
                isHovered ? ActiveTextBrush : AxisTextBrush,
                isHovered ? SemiBoldTypeface : MediumTypeface);
            context.DrawText(xText, new Point(centerX - xText.Width / 2d, bottomY + 8));
        }

        // 3. Floating white tooltip card on hover
        if (_hoveredIndex >= 0 && _hoveredIndex < count)
        {
            DrawTooltip(
                context,
                items[_hoveredIndex],
                _barTopRects[_hoveredIndex],
                padLeft,
                plotW,
                plotH,
                s1Brush,
                s2Brush,
                s3Brush);
        }
    }

    private void DrawTooltip(
        DrawingContext ctx,
        StackedOverviewBarItem item,
        Rect barRect,
        double padLeft,
        double plotW,
        double plotH,
        IBrush s1Brush,
        IBrush s2Brush,
        IBrush s3Brush)
    {
        string title = string.IsNullOrWhiteSpace(item.TooltipTitle) ? item.Label : item.TooltipTitle!;
        var titleTxt = CreateText(title, 11.5, ActiveTextBrush, SemiBoldTypeface);

        // Order rows matching visual hierarchy in the reference: Primary (Series2), Secondary (Series3), Base (Series1)
        var rows = new[]
        {
            (Dot: s2Brush, Label: CreateText(Series2Label, 11, TooltipLabelBrush, RegularTypeface),
             Value: CreateText(FormatValue(item.Series2Value), 10.5, BadgeMintFg, SemiBoldTypeface),
             BadgeBg: BadgeMintBg),
            (Dot: s3Brush, Label: CreateText(Series3Label, 11, TooltipLabelBrush, RegularTypeface),
             Value: CreateText(FormatValue(item.Series3Value), 10.5, BadgeAmberFg, SemiBoldTypeface),
             BadgeBg: BadgeAmberBg),
            (Dot: s1Brush, Label: CreateText(Series1Label, 11, TooltipLabelBrush, RegularTypeface),
             Value: CreateText(FormatValue(item.Series1Value), 10.5, BadgeRoseFg, SemiBoldTypeface),
             BadgeBg: BadgeRoseBg)
        };

        const double padX = 12d;
        const double padY = 10d;
        const double dotSize = 9d;
        const double dotGap = 7d;
        const double colGap = 14d;
        const double badgePadX = 7d;
        const double badgeH = 19d;
        const double rowStep = 24d;

        double maxLabelW = rows.Max(r => r.Label.Width);
        double maxBadgeW = rows.Max(r => Math.Max(34d, r.Value.Width + badgePadX * 2d));
        double contentW = Math.Max(titleTxt.Width, dotSize + dotGap + maxLabelW + colGap + maxBadgeW);
        double boxW = Math.Ceiling(contentW + padX * 2d);
        double boxH = Math.Ceiling(padY + titleTxt.Height + 10d + rows.Length * rowStep - 4d + padY);

        // Position tooltip cleanly beside hovered column, flipping left if near right edge
        double bx = barRect.Right + 10d;
        if (bx + boxW > padLeft + plotW)
        {
            bx = barRect.Left - boxW - 10d;
        }
        bx = Math.Clamp(bx, padLeft + 2d, Math.Max(padLeft + 2d, padLeft + plotW - boxW - 2d));

        double by = barRect.Top - 6d;
        by = Math.Clamp(by, PadTop + 2d, Math.Max(PadTop + 2d, PadTop + plotH - boxH - 4d));

        // Soft layered drop shadow
        ctx.DrawRectangle(TooltipShadowOuter, null, new RoundedRect(new Rect(bx - 1, by + 5, boxW + 2, boxH + 2), 11));
        ctx.DrawRectangle(TooltipShadowInner, null, new RoundedRect(new Rect(bx, by + 2, boxW, boxH), 10));

        // Crisp white floating card
        ctx.DrawRectangle(Brushes.White, TooltipBorderPen, new RoundedRect(new Rect(bx, by, boxW, boxH), 10));

        // Header
        ctx.DrawText(titleTxt, new Point(bx + padX, by + padY));

        // Rows
        double rowY = by + padY + titleTxt.Height + 10d;
        double badgeRightX = bx + boxW - padX;

        for (int r = 0; r < rows.Length; r++)
        {
            var row = rows[r];
            double centerY = rowY + badgeH / 2d;

            // Colored rounded square dot
            ctx.DrawRectangle(
                row.Dot,
                null,
                new RoundedRect(new Rect(bx + padX, centerY - dotSize / 2d, dotSize, dotSize), 2.5));

            // Series label
            ctx.DrawText(row.Label, new Point(bx + padX + dotSize + dotGap, centerY - row.Label.Height / 2d));

            // Pastel value badge
            double badgeW = Math.Max(34d, row.Value.Width + badgePadX * 2d);
            double badgeX = badgeRightX - badgeW;
            ctx.DrawRectangle(
                row.BadgeBg,
                null,
                new RoundedRect(new Rect(badgeX, rowY, badgeW, badgeH), 5));

            ctx.DrawText(
                row.Value,
                new Point(badgeX + (badgeW - row.Value.Width) / 2d, centerY - row.Value.Height / 2d));

            rowY += rowStep;
        }
    }

    private static double SafePositive(double v)
        => double.IsNaN(v) || double.IsInfinity(v) || v <= 0d ? 0d : v;

    private static double ComputeNiceStep(double maxVal, int steps)
    {
        double rawStep = maxVal / steps;
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1e-6, rawStep))));
        double normalized = rawStep / magnitude;

        double niceNormalized = normalized switch
        {
            <= 1.0 => 1.0,
            <= 2.0 => 2.0,
            <= 2.5 => 2.5,
            <= 5.0 => 5.0,
            _ => 10.0
        };

        return Math.Max(1d, Math.Ceiling(niceNormalized * magnitude));
    }

    private static string FormatAxisNumber(double val)
    {
        if (val >= 1_000_000) return $"{val / 1_000_000:0.#}M";
        if (val >= 10_000) return $"{val:0}";
        return $"{val:0}";
    }

    private static string FormatValue(double val)
    {
        double safe = SafePositive(val);
        return Math.Abs(safe - Math.Round(safe)) < 0.001
            ? safe.ToString("N0", CultureInfo.InvariantCulture)
            : safe.ToString("N1", CultureInfo.InvariantCulture);
    }

    private static FormattedText CreateText(string text, double size, IBrush brush, Typeface typeface)
        => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush);
}
