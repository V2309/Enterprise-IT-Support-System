using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Dialogs;

public partial class MachineMetricsDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly MachineStatusDto _machine = null!;

    public MachineMetricsDialog()
    {
        InitializeComponent();
    }

    public MachineMetricsDialog(DashboardViewModel viewModel, MachineStatusDto machine) : this()
    {
        _viewModel = viewModel;
        _machine = machine;

        RefreshData();

        AttachedToVisualTree += (_, _) =>
        {
            _viewModel.OnMetricsHistoryUpdated -= OnMetricsUpdated;
            _viewModel.OnMetricsHistoryUpdated += OnMetricsUpdated;
        };

        DetachedFromVisualTree += (_, _) =>
        {
            _viewModel.OnMetricsHistoryUpdated -= OnMetricsUpdated;
        };
    }

    private void OnMetricsUpdated(string machineName)
    {
        if (_machine.MachineName.Equals(machineName, StringComparison.OrdinalIgnoreCase))
        {
            Dispatcher.UIThread.Invoke(RefreshData);
        }
    }

    private void BtnClose_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private void BtnOpenTaskManager_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.ShowCustomModal(new MachineTaskManagerDialog(_viewModel, _machine));

    private void SeriesToggle_Click(object? sender, RoutedEventArgs e)
    {
        LiveChart.ShowCpu = TglCpu.IsChecked == true;
        LiveChart.ShowRam = TglRam.IsChecked == true;
        LiveChart.ShowDisk = TglDisk.IsChecked == true;

        TglCpu.Opacity = LiveChart.ShowCpu ? 1.0 : 0.45;
        TglRam.Opacity = LiveChart.ShowRam ? 1.0 : 0.45;
        TglDisk.Opacity = LiveChart.ShowDisk ? 1.0 : 0.45;

        LiveChart.RefreshSeriesVisibility();
    }

    private void RefreshData()
    {
        TxtModalMachineName.Text = $"Máy: {_machine.MachineName}";
        TxtModalMachineSub.Text = $"Nhân viên: {_machine.UserName} • Dung lượng RAM: {_machine.TotalRamGB:0.#} GB • Ổ C: {_machine.TotalDiskSpaceGB:0.#} GB";

        var history = _viewModel.GetMetricsHistory(_machine.MachineName, _machine.RamUsagePercent, _machine.DiskUsagePercent);
        if (history.Count == 0) return;

        var last = history.Last();
        double peakRam = history.Max(p => p.RamUsagePercent);
        double avgRam = history.Average(p => p.RamUsagePercent);
        double avgCpu = history.Average(p => p.CpuUsagePercent);

        TxtModalCurrentCpu.Text = $"{last.CpuUsagePercent:0.0}%";
        TxtModalAvgCpu.Text = $"TB: {avgCpu:0.0}%";

        TxtModalCurrentRam.Text = $"{last.RamUsagePercent:0.0}%";
        TxtModalAvgRam.Text = $"TB: {avgRam:0.0}%";

        TxtModalPeakRam.Text = $"{peakRam:0.0}%";

        TxtModalDiskStatus.Text = $"{last.DiskUsagePercent:0.0}%";
        TxtModalDiskFree.Text = $"Trống: {last.FreeDiskSpaceGB:0.0} GB";

        LiveChart.UpdatePoints(history);
        PopulateRecentSamples(history);
    }

    private void PopulateRecentSamples(List<MetricPoint> history)
    {
        RecentSamplesStack.Children.Clear();
        var recent4 = history.TakeLast(4).Reverse().ToList();

        foreach (var pt in recent4)
        {
            var dock = new DockPanel { Margin = new Thickness(0, 1.5) };

            var timeBlock = new TextBlock
            {
                Text = pt.TimeLabel,
                FontSize = 11.5,
                Foreground = Brush.Parse("#64748B"),
                Width = 80,
                VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center
            };
            DockPanel.SetDock(timeBlock, Dock.Left);
            dock.Children.Add(timeBlock);

            var cpuBlock = new TextBlock
            {
                Text = $"CPU: {pt.CpuUsagePercent:0.0}%",
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = Brush.Parse("#2563EB"),
                Width = 120,
                VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center
            };
            DockPanel.SetDock(cpuBlock, Dock.Left);
            dock.Children.Add(cpuBlock);

            var ramBlock = new TextBlock
            {
                Text = $"RAM: {pt.RamUsagePercent:0.0}%",
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = pt.RamUsagePercent >= 85 ? Brush.Parse("#DC2626") : Brush.Parse("#7C3AED"),
                Width = 120,
                VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center
            };
            DockPanel.SetDock(ramBlock, Dock.Left);
            dock.Children.Add(ramBlock);

            var diskBlock = new TextBlock
            {
                Text = $"Ổ C: {pt.DiskUsagePercent:0.0}%",
                FontSize = 11.5,
                FontWeight = FontWeight.Medium,
                Foreground = Brush.Parse("#059669"),
                Width = 120,
                VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Center
            };
            DockPanel.SetDock(diskBlock, Dock.Left);
            dock.Children.Add(diskBlock);

            bool isWarning = pt.RamUsagePercent >= 85 || pt.CpuUsagePercent >= 90;
            var badge = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 2.5),
                HorizontalAlignment = global::Avalonia.Layout.HorizontalAlignment.Right,
                Background = isWarning ? Brush.Parse("#FEF2F2") : Brush.Parse("#ECFDF5"),
                BorderBrush = isWarning ? Brush.Parse("#FECACA") : Brush.Parse("#A7F3D0"),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = isWarning ? "Cảnh báo" : "Ổn định",
                    FontSize = 10.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = isWarning ? Brush.Parse("#DC2626") : Brush.Parse("#059669")
                }
            };
            DockPanel.SetDock(badge, Dock.Right);
            dock.Children.Add(badge);

            RecentSamplesStack.Children.Add(dock);
        }
    }
}
