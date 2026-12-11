using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Controls;

/// <summary>
/// Barcode-style vertical tick progress meter for alert and utilization cards.
/// Renders a crisp horizontal row of vertical rounded ticks colored proportionally to Percentage (0..100).
/// </summary>
public class TickProgressBarControl : Control
{
    private static readonly IBrush DefaultActiveBrush = new SolidColorBrush(Color.Parse("#F97316"));
    private static readonly IBrush DefaultInactiveBrush = new SolidColorBrush(Color.Parse("#E5E7EB"));

    public static readonly StyledProperty<double> PercentageProperty =
        AvaloniaProperty.Register<TickProgressBarControl, double>(nameof(Percentage), 0d);

    public static readonly StyledProperty<IBrush?> ActiveBrushProperty =
        AvaloniaProperty.Register<TickProgressBarControl, IBrush?>(nameof(ActiveBrush), DefaultActiveBrush);

    public static readonly StyledProperty<IBrush?> InactiveBrushProperty =
        AvaloniaProperty.Register<TickProgressBarControl, IBrush?>(nameof(InactiveBrush), DefaultInactiveBrush);

    public static readonly StyledProperty<int> TickCountProperty =
        AvaloniaProperty.Register<TickProgressBarControl, int>(nameof(TickCount), 40);

    public static readonly StyledProperty<double> TickGapProperty =
        AvaloniaProperty.Register<TickProgressBarControl, double>(nameof(TickGap), 2.5d);

    public static readonly StyledProperty<double> TickCornerRadiusProperty =
        AvaloniaProperty.Register<TickProgressBarControl, double>(nameof(TickCornerRadius), 1.5d);

    static TickProgressBarControl()
    {
        AffectsRender<TickProgressBarControl>(
            PercentageProperty,
            ActiveBrushProperty,
            InactiveBrushProperty,
            TickCountProperty,
            TickGapProperty,
            TickCornerRadiusProperty);
    }

    public TickProgressBarControl()
    {
        ClipToBounds = true;
    }

    public double Percentage
    {
        get => GetValue(PercentageProperty);
        set => SetValue(PercentageProperty, value);
    }

    public IBrush? ActiveBrush
    {
        get => GetValue(ActiveBrushProperty);
        set => SetValue(ActiveBrushProperty, value);
    }

    public IBrush? InactiveBrush
    {
        get => GetValue(InactiveBrushProperty);
        set => SetValue(InactiveBrushProperty, value);
    }

    public int TickCount
    {
        get => GetValue(TickCountProperty);
        set => SetValue(TickCountProperty, value);
    }

    public double TickGap
    {
        get => GetValue(TickGapProperty);
        set => SetValue(TickGapProperty, value);
    }

    public double TickCornerRadius
    {
        get => GetValue(TickCornerRadiusProperty);
        set => SetValue(TickCornerRadiusProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double desiredW = double.IsInfinity(availableSize.Width) ? 200d : availableSize.Width;
        double desiredH = double.IsInfinity(availableSize.Height) ? 18d : Math.Min(18d, availableSize.Height);
        return new Size(desiredW, desiredH);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        double width = Bounds.Width;
        double height = Bounds.Height;
        if (width < 8 || height < 4) return;

        double gap = Math.Clamp(TickGap, 1d, 8d);
        int requestedCount = Math.Clamp(TickCount, 4, 120);

        // Keep ticks visually crisp (at least ~2px wide) on narrow containers
        int maxFittingCount = Math.Max(4, (int)Math.Floor((width + gap) / (2.2 + gap)));
        int count = Math.Min(requestedCount, maxFittingCount);

        double tickW = (width - gap * (count - 1)) / count;
        if (tickW < 1d) return;

        double pct = double.IsNaN(Percentage) || double.IsInfinity(Percentage)
            ? 0d
            : Math.Clamp(Percentage, 0d, 100d);

        int filledCount;
        if (pct <= 0d)
        {
            filledCount = 0;
        }
        else if (pct >= 100d)
        {
            filledCount = count;
        }
        else
        {
            filledCount = Math.Max(1, (int)Math.Round(count * (pct / 100d)));
        }

        IBrush activeBrush = ActiveBrush ?? DefaultActiveBrush;
        IBrush inactiveBrush = InactiveBrush ?? DefaultInactiveBrush;
        double radius = Math.Min(Math.Max(0d, TickCornerRadius), Math.Min(tickW, height) / 2d);

        for (int i = 0; i < count; i++)
        {
            double x = i * (tickW + gap);
            var rect = new Rect(x, 0, tickW, height);
            context.DrawRectangle(
                i < filledCount ? activeBrush : inactiveBrush,
                null,
                new RoundedRect(rect, radius));
        }
    }
}
