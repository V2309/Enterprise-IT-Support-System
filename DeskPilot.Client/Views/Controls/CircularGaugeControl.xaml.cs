using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeskPilot.Client.Helpers;

namespace DeskPilot.Client.Views.Controls
{
    public partial class CircularGaugeControl : UserControl
    {
        private static readonly SolidColorBrush WarningAmberBrush = CreateFrozenBrush(245, 158, 11);
        private static readonly SolidColorBrush DangerRedBrush = CreateFrozenBrush(239, 68, 68);

        private SolidColorBrush _normalBrush = CreateFrozenBrush(16, 185, 129);

        public static readonly DependencyProperty LabelProperty =
            DependencyProperty.Register(
                nameof(Label),
                typeof(string),
                typeof(CircularGaugeControl),
                new PropertyMetadata(string.Empty, OnAppearanceChanged));

        public static readonly DependencyProperty PercentageProperty =
            DependencyProperty.Register(
                nameof(Percentage),
                typeof(double),
                typeof(CircularGaugeControl),
                new PropertyMetadata(0.0, OnAppearanceChanged));

        public static readonly DependencyProperty DetailTextProperty =
            DependencyProperty.Register(
                nameof(DetailText),
                typeof(string),
                typeof(CircularGaugeControl),
                new PropertyMetadata(string.Empty, OnAppearanceChanged));

        public static readonly DependencyProperty NormalColorProperty =
            DependencyProperty.Register(
                nameof(NormalColor),
                typeof(Color),
                typeof(CircularGaugeControl),
                new PropertyMetadata(Color.FromRgb(16, 185, 129), OnNormalColorChanged));

        public CircularGaugeControl()
        {
            InitializeComponent();
            UpdateGauge();
        }

        public string Label
        {
            get => (string)GetValue(LabelProperty);
            set => SetValue(LabelProperty, value);
        }

        public double Percentage
        {
            get => (double)GetValue(PercentageProperty);
            set => SetValue(PercentageProperty, value);
        }

        public string DetailText
        {
            get => (string)GetValue(DetailTextProperty);
            set => SetValue(DetailTextProperty, value);
        }

        public Color NormalColor
        {
            get => (Color)GetValue(NormalColorProperty);
            set => SetValue(NormalColorProperty, value);
        }

        private static void OnNormalColorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not CircularGaugeControl control) return;
            var brush = new SolidColorBrush((Color)e.NewValue);
            brush.Freeze();
            control._normalBrush = brush;
            control.UpdateGauge();
        }

        private static void OnAppearanceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is CircularGaugeControl control)
            {
                control.UpdateGauge();
            }
        }

        private void UpdateGauge()
        {
            TxtLabel.Text = Label;
            TxtDetail.Text = DetailText;
            TxtPercent.Text = $"{Math.Round(Percentage)}%";
            ArcPath.Data = CreateArcGeometry(Percentage);
            ArcPath.Stroke = GetGaugeBrush(Percentage);
        }

        private SolidColorBrush GetGaugeBrush(double percentage)
        {
            if (percentage >= AppConstants.HealthThresholds.GaugeDangerPercent) return DangerRedBrush;
            if (percentage >= AppConstants.HealthThresholds.GaugeWarningPercent) return WarningAmberBrush;
            return _normalBrush;
        }

        private static Geometry CreateArcGeometry(double percentage, double radius = 29)
        {
            percentage = Math.Max(0.5, Math.Min(99.5, percentage));
            double angle = (percentage / 100.0) * 360.0;
            double startAngle = -90;
            double endAngle = startAngle + angle;

            const double center = 38.0; // 76px / 2
            Point startPoint = PointOnCircle(center, center, radius, startAngle);
            Point endPoint = PointOnCircle(center, center, radius, endAngle);
            bool isLargeArc = angle > 180.0;

            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(startPoint, false, false);
                ctx.ArcTo(endPoint, new Size(radius, radius), 0, isLargeArc, SweepDirection.Clockwise, true, false);
            }
            geometry.Freeze();
            return geometry;
        }

        private static Point PointOnCircle(double cx, double cy, double r, double angleDegrees)
        {
            double rad = angleDegrees * Math.PI / 180.0;
            return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
