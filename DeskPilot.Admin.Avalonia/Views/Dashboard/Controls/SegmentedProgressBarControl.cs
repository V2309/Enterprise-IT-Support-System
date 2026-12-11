using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Controls;

/// <summary>
/// Horizontal multi-segment rounded pill progress bar for KPI summary cards.
/// Renders 2-4 proportional rounded pill segments with clean gaps and a soft track fallback when all values are zero.
/// </summary>
public class SegmentedProgressBarControl : Control
{
    private static readonly IBrush DefaultBrush1 = new SolidColorBrush(Color.Parse("#2563EB"));
    private static readonly IBrush DefaultBrush2 = new SolidColorBrush(Color.Parse("#FB8B5A"));
    private static readonly IBrush DefaultBrush3 = new SolidColorBrush(Color.Parse("#4ADE80"));
    private static readonly IBrush DefaultBrush4 = new SolidColorBrush(Color.Parse("#8B5CF6"));
    private static readonly IBrush DefaultTrackBrush = new SolidColorBrush(Color.Parse("#F1F5F9"));

    public static readonly StyledProperty<double> Value1Property =
        AvaloniaProperty.Register<SegmentedProgressBarControl, double>(nameof(Value1), 0d);

    public static readonly StyledProperty<double> Value2Property =
        AvaloniaProperty.Register<SegmentedProgressBarControl, double>(nameof(Value2), 0d);

    public static readonly StyledProperty<double> Value3Property =
        AvaloniaProperty.Register<SegmentedProgressBarControl, double>(nameof(Value3), 0d);

    public static readonly StyledProperty<double> Value4Property =
        AvaloniaProperty.Register<SegmentedProgressBarControl, double>(nameof(Value4), 0d);

    public static readonly StyledProperty<IBrush?> Brush1Property =
        AvaloniaProperty.Register<SegmentedProgressBarControl, IBrush?>(nameof(Brush1), DefaultBrush1);

    public static readonly StyledProperty<IBrush?> Brush2Property =
        AvaloniaProperty.Register<SegmentedProgressBarControl, IBrush?>(nameof(Brush2), DefaultBrush2);

    public static readonly StyledProperty<IBrush?> Brush3Property =
        AvaloniaProperty.Register<SegmentedProgressBarControl, IBrush?>(nameof(Brush3), DefaultBrush3);

    public static readonly StyledProperty<IBrush?> Brush4Property =
        AvaloniaProperty.Register<SegmentedProgressBarControl, IBrush?>(nameof(Brush4), DefaultBrush4);

    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<SegmentedProgressBarControl, IBrush?>(nameof(TrackBrush), DefaultTrackBrush);

    public static readonly StyledProperty<double> SegmentGapProperty =
        AvaloniaProperty.Register<SegmentedProgressBarControl, double>(nameof(SegmentGap), 4d);

    public static readonly StyledProperty<double> CornerRadiusProperty =
        AvaloniaProperty.Register<SegmentedProgressBarControl, double>(nameof(CornerRadius), 4d);

    static SegmentedProgressBarControl()
    {
        AffectsRender<SegmentedProgressBarControl>(
            Value1Property,
            Value2Property,
            Value3Property,
            Value4Property,
            Brush1Property,
            Brush2Property,
            Brush3Property,
            Brush4Property,
            TrackBrushProperty,
            SegmentGapProperty,
            CornerRadiusProperty);
    }

    public SegmentedProgressBarControl()
    {
        ClipToBounds = true;
    }

    public double Value1
    {
        get => GetValue(Value1Property);
        set => SetValue(Value1Property, value);
    }

    public double Value2
    {
        get => GetValue(Value2Property);
        set => SetValue(Value2Property, value);
    }

    public double Value3
    {
        get => GetValue(Value3Property);
        set => SetValue(Value3Property, value);
    }

    public double Value4
    {
        get => GetValue(Value4Property);
        set => SetValue(Value4Property, value);
    }

    public IBrush? Brush1
    {
        get => GetValue(Brush1Property);
        set => SetValue(Brush1Property, value);
    }

    public IBrush? Brush2
    {
        get => GetValue(Brush2Property);
        set => SetValue(Brush2Property, value);
    }

    public IBrush? Brush3
    {
        get => GetValue(Brush3Property);
        set => SetValue(Brush3Property, value);
    }

    public IBrush? Brush4
    {
        get => GetValue(Brush4Property);
        set => SetValue(Brush4Property, value);
    }

    public IBrush? TrackBrush
    {
        get => GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    public double SegmentGap
    {
        get => GetValue(SegmentGapProperty);
        set => SetValue(SegmentGapProperty, value);
    }

    public double CornerRadius
    {
        get => GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double desiredW = double.IsInfinity(availableSize.Width) ? 160d : availableSize.Width;
        double desiredH = double.IsInfinity(availableSize.Height) ? 8d : Math.Min(8d, availableSize.Height);
        return new Size(desiredW, desiredH);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width < 2 || height < 2) return;

        double radius = Math.Clamp(CornerRadius, 0d, height / 2d);

        var active = new List<(double Value, IBrush Brush)>(4);
        AddIfPositive(active, Value1, Brush1 ?? DefaultBrush1);
        AddIfPositive(active, Value2, Brush2 ?? DefaultBrush2);
        AddIfPositive(active, Value3, Brush3 ?? DefaultBrush3);
        AddIfPositive(active, Value4, Brush4 ?? DefaultBrush4);

        if (active.Count == 0)
        {
            context.DrawRectangle(
                TrackBrush ?? DefaultTrackBrush,
                null,
                new RoundedRect(new Rect(0, 0, width, height), radius));
            return;
        }

        double gap = Math.Max(0d, SegmentGap);
        double totalGaps = gap * (active.Count - 1);
        if (totalGaps >= width * 0.5)
        {
            gap = Math.Max(1d, (width * 0.25) / Math.Max(1, active.Count - 1));
            totalGaps = gap * (active.Count - 1);
        }

        double usableWidth = Math.Max(0d, width - totalGaps);
        if (usableWidth <= 0d) return;

        double totalValue = 0d;
        for (int i = 0; i < active.Count; i++)
        {
            totalValue += active[i].Value;
        }

        // Compute proportional widths with a small minimum visible pill width
        double minPillW = Math.Min(Math.Max(height, 6d), usableWidth / active.Count);
        var widths = new double[active.Count];
        double sumW = 0d;

        for (int i = 0; i < active.Count; i++)
        {
            double rawW = (active[i].Value / totalValue) * usableWidth;
            widths[i] = Math.Max(minPillW, rawW);
            sumW += widths[i];
        }

        // Re-normalize if minimum width clamping pushed total over usableWidth
        if (sumW > usableWidth && sumW > 0d)
        {
            double excess = sumW - usableWidth;
            double shrinkable = 0d;
            for (int i = 0; i < widths.Length; i++)
            {
                shrinkable += Math.Max(0d, widths[i] - minPillW);
            }

            if (shrinkable > 0.001)
            {
                for (int i = 0; i < widths.Length; i++)
                {
                    double room = Math.Max(0d, widths[i] - minPillW);
                    widths[i] -= excess * (room / shrinkable);
                }
            }
            else
            {
                double scale = usableWidth / sumW;
                for (int i = 0; i < widths.Length; i++)
                {
                    widths[i] *= scale;
                }
            }
        }

        double x = 0d;
        for (int i = 0; i < active.Count; i++)
        {
            double segW = Math.Max(0d, widths[i]);
            if (i == active.Count - 1)
            {
                segW = Math.Max(0d, width - x);
            }

            if (segW > 0.5)
            {
                double segRadius = Math.Min(radius, segW / 2d);
                context.DrawRectangle(
                    active[i].Brush,
                    null,
                    new RoundedRect(new Rect(x, 0, segW, height), segRadius));
            }

            x += segW + gap;
        }
    }

    private static void AddIfPositive(List<(double Value, IBrush Brush)> list, double value, IBrush brush)
    {
        if (!double.IsNaN(value) && !double.IsInfinity(value) && value > 0d)
        {
            list.Add((value, brush));
        }
    }
}
