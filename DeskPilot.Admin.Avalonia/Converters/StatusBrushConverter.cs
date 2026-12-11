using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace DeskPilot.Admin.Avalonia.Converters;

public enum StatusBrushRole
{
    Background,
    Foreground,
    Border,
    Dot
}

/// <summary>
/// Converts domain status strings or active-state booleans into cached Avalonia <see cref="IBrush"/>es,
/// decoupling Avalonia views from hex color strings on Shared DTOs.
/// </summary>
public sealed class StatusBrushConverter : IValueConverter
{
    public static readonly StatusBrushConverter Background = new(StatusBrushRole.Background);
    public static readonly StatusBrushConverter Foreground = new(StatusBrushRole.Foreground);
    public static readonly StatusBrushConverter Border = new(StatusBrushRole.Border);
    public static readonly StatusBrushConverter Dot = new(StatusBrushRole.Dot);

    private readonly StatusBrushRole _role;

    private static readonly StatusPalette Green = new("#ecfdf5", "#059669", "#a7f3d0", "#10b981");
    private static readonly StatusPalette Blue = new("#eff6ff", "#2563eb", "#bfdbfe", "#3b82f6");
    private static readonly StatusPalette Purple = new("#f5f3ff", "#7c3aed", "#ddd6fe", "#8b5cf6");
    private static readonly StatusPalette Amber = new("#fffbeb", "#d97706", "#fde68a", "#f59e0b");
    private static readonly StatusPalette Red = new("#fef2f2", "#dc2626", "#fecaca", "#ef4444");
    private static readonly StatusPalette Slate = new("#f1f5f9", "#64748b", "#e2e8f0", "#94a3b8");

    public StatusBrushConverter() : this(StatusBrushRole.Background)
    {
    }

    public StatusBrushConverter(StatusBrushRole role)
    {
        _role = role;
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var palette = value switch
        {
            bool isActive => isActive ? Green : Slate,
            string status => ResolvePalette(status),
            _ => Slate
        };

        return _role switch
        {
            StatusBrushRole.Background => palette.Bg,
            StatusBrushRole.Foreground => palette.Fg,
            StatusBrushRole.Border => palette.Border,
            StatusBrushRole.Dot => palette.Dot,
            _ => palette.Bg
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();

    private static StatusPalette ResolvePalette(string status) => status switch
    {
        "InUse" or "Completed" or "Returned" or "Đã trả" => Green,
        "InStock" or "Planned" or "Borrowing" or "Đang mượn" => Blue,
        "Borrowed" => Purple,
        "Maintenance" or "InProgress" or "Pending" or "Chờ duyệt" => Amber,
        "Broken" or "Overdue" or "Quá hạn" or "Rejected" or "Đã từ chối" => Red,
        _ => Slate
    };

    private sealed class StatusPalette
    {
        public IBrush Bg { get; }
        public IBrush Fg { get; }
        public IBrush Border { get; }
        public IBrush Dot { get; }

        public StatusPalette(string bg, string fg, string border, string dot)
        {
            Bg = Brush.Parse(bg);
            Fg = Brush.Parse(fg);
            Border = Brush.Parse(border);
            Dot = Brush.Parse(dot);
        }
    }
}
