using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Admin.Avalonia.Views.Dashboard.Controls;
using DeskPilot.Admin.Avalonia.Views.Dashboard.Dialogs;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class DashboardView : UserControl
{
    private DashboardViewModel? _subscribedVm;
    private bool _barModeOperations;

    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public DashboardView()
    {
        InitializeComponent();

        DataContextChanged += (_, _) => RebindViewModel();
        AttachedToVisualTree += (_, _) =>
        {
            RebindViewModel();
            RefreshAllCharts();
        };
        DetachedFromVisualTree += (_, _) => UnsubscribeViewModel();
    }

    private MainWindow? HostWindow => TopLevel.GetTopLevel(this) as MainWindow;

    private void RebindViewModel()
    {
        if (ReferenceEquals(_subscribedVm, ViewModel)) return;
        UnsubscribeViewModel();

        _subscribedVm = ViewModel;
        if (_subscribedVm == null) return;

        _subscribedVm.OnFleetMetricsUpdated += OnFleetMetricsUpdated;
        _subscribedVm.Devices.CollectionChanged += OnAnalyticsSourceChanged;
        _subscribedVm.Machines.CollectionChanged += OnAnalyticsSourceChanged;
        _subscribedVm.Tickets.CollectionChanged += OnAnalyticsSourceChanged;
        _subscribedVm.ActionLogs.CollectionChanged += OnAnalyticsSourceChanged;
        _subscribedVm.DeviceBorrows.CollectionChanged += OnAnalyticsSourceChanged;
        _subscribedVm.MaintenanceSchedules.CollectionChanged += OnAnalyticsSourceChanged;

        RefreshAllCharts();
    }

    private void UnsubscribeViewModel()
    {
        if (_subscribedVm == null) return;

        _subscribedVm.OnFleetMetricsUpdated -= OnFleetMetricsUpdated;
        _subscribedVm.Devices.CollectionChanged -= OnAnalyticsSourceChanged;
        _subscribedVm.Machines.CollectionChanged -= OnAnalyticsSourceChanged;
        _subscribedVm.Tickets.CollectionChanged -= OnAnalyticsSourceChanged;
        _subscribedVm.ActionLogs.CollectionChanged -= OnAnalyticsSourceChanged;
        _subscribedVm.DeviceBorrows.CollectionChanged -= OnAnalyticsSourceChanged;
        _subscribedVm.MaintenanceSchedules.CollectionChanged -= OnAnalyticsSourceChanged;
        _subscribedVm = null;
    }

    private void OnFleetMetricsUpdated()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_barModeOperations) RefreshBarChart();
        });
    }

    private void OnAnalyticsSourceChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            RefreshActivityTrendChart();
            RefreshDonutChart();
            RefreshBarChart();
        });
    }

    private void RefreshAllCharts()
    {
        RefreshActivityTrendChart();
        RefreshDonutChart();
        RefreshBarChart();
    }

    private void RefreshActivityTrendChart()
    {
        if (ViewModel == null) return;

        var today = DateTime.Today;
        var days = Enumerable.Range(0, 7)
            .Select(offset => today.AddDays(offset - 6))
            .ToList();

        var points = new List<ActivityTrendPoint>(7);
        int totalTickets = 0;
        int totalActions = 0;
        int totalBorrows = 0;

        foreach (var day in days)
        {
            int tickets = ViewModel.Tickets.Count(t => t.CreatedAt.Date == day);
            int actions = ViewModel.ActionLogs.Count(a => a.ExecutedAt.Date == day);
            int borrows = ViewModel.DeviceBorrows.Count(b =>
            {
                var localDate = b.BorrowDate.Kind == DateTimeKind.Utc ? b.BorrowDate.ToLocalTime().Date : b.BorrowDate.Date;
                return localDate == day;
            });

            totalTickets += tickets;
            totalActions += actions;
            totalBorrows += borrows;

            points.Add(new ActivityTrendPoint(day.ToString("dd/MM"), tickets, actions, borrows));
        }

        ActivityTrendChart.UpdateData(points);
        TxtTrendActionsPill.Text = $"Lệnh ({totalActions})";
        TxtTrendTicketsPill.Text = $"Sự cố ({totalTickets})";
        TxtTrendBorrowsPill.Text = $"Mượn ({totalBorrows})";
    }

    private void RefreshDonutChart()
    {
        if (ViewModel == null) return;

        var devices = ViewModel.Devices;
        int inUse = devices.Count(d => d.Status.Equals("InUse", StringComparison.OrdinalIgnoreCase));
        int inStock = devices.Count(d => d.Status.Equals("InStock", StringComparison.OrdinalIgnoreCase));
        int borrowed = devices.Count(d => d.Status.Equals("Borrowed", StringComparison.OrdinalIgnoreCase));
        int maintenance = devices.Count(d => d.Status.Equals("Maintenance", StringComparison.OrdinalIgnoreCase));
        int broken = devices.Count(d => d.Status.Equals("Broken", StringComparison.OrdinalIgnoreCase) || d.Status.Equals("Disposed", StringComparison.OrdinalIgnoreCase));

        var allLegend = new List<DonutSegment>
        {
            new("Đang dùng", inUse, "#10B981"),
            new("Trong kho", inStock, "#2563EB"),
            new("Cho mượn", borrowed, "#7C3AED"),
            new("Bảo trì", maintenance, "#F59E0B"),
            new("Hỏng/Hủy", broken, "#EF4444")
        };

        DeviceStatusDonut.UpdateData(allLegend, "Thiết bị");

        DonutLegendPanel.Children.Clear();
        foreach (var seg in allLegend.Where(s => s.Value > 0).DefaultIfEmpty(new DonutSegment("Chưa có dữ liệu", 0, "#94A3B8")))
        {
            var item = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 5,
                Margin = new Thickness(6, 2, 6, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            item.Children.Add(new Ellipse
            {
                Width = 7,
                Height = 7,
                Fill = Brush.Parse(seg.ColorHex),
                VerticalAlignment = VerticalAlignment.Center
            });
            item.Children.Add(new TextBlock
            {
                Text = seg.Value > 0 ? $"{seg.Label} ({seg.Value:0})" : seg.Label,
                FontSize = 10.5,
                FontWeight = FontWeight.Medium,
                Foreground = Brush.Parse("#475569"),
                VerticalAlignment = VerticalAlignment.Center
            });
            DonutLegendPanel.Children.Add(item);
        }
    }

    private void RefreshBarChart()
    {
        if (ViewModel == null) return;

        if (_barModeOperations)
        {
            TxtBarChartTitle.Text = "Tổng quan Vận hành";
            TxtBarChartSub.Text = "Trạng thái máy trạm, sự cố & quá hạn";

            int overdueMaint = ViewModel.MaintenanceSchedules.Count(m => m.IsOverdue);
            var opsItems = new List<BarChartItem>
            {
                new("Online", ViewModel.OnlineCount, "#10B981"),
                new("Offline", ViewModel.OfflineCount, "#94A3B8"),
                new("Tickets", ViewModel.Tickets.Count, "#F59E0B"),
                new("Đang mượn", ViewModel.BorrowingCount, "#2563EB"),
                new("Quá hạn", ViewModel.OverdueBorrowCount + overdueMaint, "#EF4444")
            };
            OverviewBarChart.UpdateData(opsItems);
        }
        else
        {
            TxtBarChartTitle.Text = "Phân bố Thiết bị";
            TxtBarChartSub.Text = "Số lượng theo danh mục tài sản";

            var devices = ViewModel.Devices;
            var grouped = new List<BarChartItem>
            {
                new("PC", devices.Count(d => d.DeviceType.Equals("Computer", StringComparison.OrdinalIgnoreCase)), "#2563EB"),
                new("Laptop", devices.Count(d => d.DeviceType.Equals("Laptop", StringComparison.OrdinalIgnoreCase)), "#4F46E5"),
                new("Máy in", devices.Count(d => d.DeviceType.Equals("Printer", StringComparison.OrdinalIgnoreCase)), "#0EA5E9"),
                new("Màn hình", devices.Count(d => d.DeviceType.Equals("Monitor", StringComparison.OrdinalIgnoreCase)), "#10B981"),
                new("Mạng", devices.Count(d => d.DeviceType.Equals("NetworkDevice", StringComparison.OrdinalIgnoreCase)), "#F59E0B"),
                new("Khác", devices.Count(d =>
                    !d.DeviceType.Equals("Computer", StringComparison.OrdinalIgnoreCase) &&
                    !d.DeviceType.Equals("Laptop", StringComparison.OrdinalIgnoreCase) &&
                    !d.DeviceType.Equals("Printer", StringComparison.OrdinalIgnoreCase) &&
                    !d.DeviceType.Equals("Monitor", StringComparison.OrdinalIgnoreCase) &&
                    !d.DeviceType.Equals("NetworkDevice", StringComparison.OrdinalIgnoreCase)), "#8B5CF6")
            };

            // Chỉ ẩn cột "Khác" nếu bằng 0 để biểu đồ gọn mắt hơn
            if (grouped[^1].Value == 0) grouped.RemoveAt(grouped.Count - 1);
            OverviewBarChart.UpdateData(grouped);
        }
    }

    private void BtnTrendActions_Click(object? sender, RoutedEventArgs e)
    {
        ActivityTrendChart.ShowActions = !ActivityTrendChart.ShowActions;
        BtnTrendActions.Opacity = ActivityTrendChart.ShowActions ? 1.0 : 0.42;
        ActivityTrendChart.RefreshSeriesVisibility();
    }

    private void BtnTrendTickets_Click(object? sender, RoutedEventArgs e)
    {
        ActivityTrendChart.ShowTickets = !ActivityTrendChart.ShowTickets;
        BtnTrendTickets.Opacity = ActivityTrendChart.ShowTickets ? 1.0 : 0.42;
        ActivityTrendChart.RefreshSeriesVisibility();
    }

    private void BtnTrendBorrows_Click(object? sender, RoutedEventArgs e)
    {
        ActivityTrendChart.ShowBorrows = !ActivityTrendChart.ShowBorrows;
        BtnTrendBorrows.Opacity = ActivityTrendChart.ShowBorrows ? 1.0 : 0.42;
        ActivityTrendChart.RefreshSeriesVisibility();
    }

    private void BtnBarModeDevices_Click(object? sender, RoutedEventArgs e)
    {
        _barModeOperations = false;
        BtnBarModeDevices.Background = Brush.Parse("#FFFFFF");
        BtnBarModeDevices.Foreground = Brush.Parse("#2563EB");
        BtnBarModeOps.Background = Brushes.Transparent;
        BtnBarModeOps.Foreground = Brush.Parse("#64748B");
        RefreshBarChart();
    }

    private void BtnBarModeOps_Click(object? sender, RoutedEventArgs e)
    {
        _barModeOperations = true;
        BtnBarModeOps.Background = Brush.Parse("#FFFFFF");
        BtnBarModeOps.Foreground = Brush.Parse("#2563EB");
        BtnBarModeDevices.Background = Brushes.Transparent;
        BtnBarModeDevices.Foreground = Brush.Parse("#64748B");
        RefreshBarChart();
    }

    private async void BtnRefreshOverview_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.RefreshOverviewAsync();
            RefreshAllCharts();
        }
    }

    private void BtnGoTickets_Click(object? sender, RoutedEventArgs e) => HostWindow?.NavigateToTickets();
    private void BtnGoLogs_Click(object? sender, RoutedEventArgs e) => HostWindow?.NavigateToLogs();
    private void BtnGoDevices_Click(object? sender, RoutedEventArgs e) => HostWindow?.NavigateToDevices();
    private void BtnGoBorrows_Click(object? sender, RoutedEventArgs e) => HostWindow?.NavigateToDeviceBorrow();
    private void BtnGoMaintenance_Click(object? sender, RoutedEventArgs e) => HostWindow?.NavigateToMaintenance();
    private void BtnGoTools_Click(object? sender, RoutedEventArgs e) => HostWindow?.NavigateToTools();
    private void BtnGoChat_Click(object? sender, RoutedEventArgs e) => HostWindow?.NavigateToChat();

    private void BtnViewMetricsHistory_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is Button btn && btn.DataContext is MachineStatusDto machine)
        {
            ModalDialogService.ShowCustomModal(new MachineMetricsDialog(ViewModel, machine));
        }
    }

    private void BtnOpenTaskManager_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is Button btn && btn.DataContext is MachineStatusDto machine)
        {
            ModalDialogService.ShowCustomModal(new MachineTaskManagerDialog(ViewModel, machine));
        }
    }

    private async void BtnClearTemp_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is Button btn && btn.DataContext is MachineStatusDto machine)
        {
            bool ok = await ModalDialogService.ShowConfirmAsync(
                "Dọn Dẹp File Tạm (%TEMP%)",
                $"Bạn có chắc chắn muốn dọn file tạm trong %TEMP% trên máy '{machine.MachineName}' để giải phóng ổ C không?",
                "Dọn rác", "Hủy");

            if (ok)
            {
                await ViewModel.SendCommandAsync(machine.MachineName, RemoteCommands.ClearTempFiles);
            }
        }
    }

    private async void BtnRestartSpooler_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is Button btn && btn.DataContext is MachineStatusDto machine)
        {
            bool ok = await ModalDialogService.ShowConfirmAsync(
                "Khởi Động Lại Spooler",
                $"Bạn có chắc chắn muốn khởi động lại dịch vụ Print Spooler trên máy '{machine.MachineName}' không?",
                "Khởi động", "Hủy");

            if (ok)
            {
                await ViewModel.SendCommandAsync(machine.MachineName, RemoteCommands.RestartSpooler);
                await ModalDialogService.ShowSuccessAsync("Đã gửi lệnh", $"Đã phát lệnh Restart Spooler tới máy {machine.MachineName}.");
            }
        }
    }

    private async void BtnFlushDns_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is Button btn && btn.DataContext is MachineStatusDto machine)
        {
            bool ok = await ModalDialogService.ShowConfirmAsync(
                "Xóa Bộ Nhớ Đệm DNS",
                $"Bạn có chắc chắn muốn flush DNS trên máy '{machine.MachineName}' không?",
                "Thực hiện", "Hủy");

            if (ok)
            {
                await ViewModel.SendCommandAsync(machine.MachineName, RemoteCommands.FlushDns);
                await ModalDialogService.ShowSuccessAsync("Đã gửi lệnh", $"Đã phát lệnh Flush DNS tới máy {machine.MachineName}.");
            }
        }
    }

    private void BtnExportReport_Click(object? sender, RoutedEventArgs e)
    {
        var vm = ViewModel;
        if (vm == null) return;

        var cmbPeriod = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Height = 38 };
        cmbPeriod.Items.Add(new ComboBoxItem { Content = "7 ngày gần nhất", Tag = "7" });
        cmbPeriod.Items.Add(new ComboBoxItem { Content = "30 ngày gần nhất", Tag = "30" });
        cmbPeriod.Items.Add(new ComboBoxItem { Content = "90 ngày gần nhất", Tag = "90" });
        cmbPeriod.Items.Add(new ComboBoxItem { Content = "Toàn bộ thời gian", Tag = "0" });
        cmbPeriod.SelectedIndex = 1;

        var cmbSection = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, Height = 38 };
        cmbSection.Items.Add(new ComboBoxItem { Content = "Tổng hợp tất cả (Tickets + Devices + Borrows + Logs)", Tag = "all" });
        cmbSection.Items.Add(new ComboBoxItem { Content = "Phiếu sự cố (Tickets & MTTR)", Tag = "tickets" });
        cmbSection.Items.Add(new ComboBoxItem { Content = "Danh mục Thiết bị CNTT (Devices)", Tag = "devices" });
        cmbSection.Items.Add(new ComboBoxItem { Content = "Lịch sử Mượn / Trả Thiết bị", Tag = "borrows" });
        cmbSection.Items.Add(new ComboBoxItem { Content = "Nhật ký thao tác (Audit Logs)", Tag = "logs" });
        cmbSection.SelectedIndex = 0;

        int GetDays() => int.TryParse((cmbPeriod.SelectedItem as ComboBoxItem)?.Tag?.ToString(), out var d) ? d : 30;
        string GetSection() => (cmbSection.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "all";

        var btnCancel = new Button { Content = "Đóng" };
        btnCancel.Classes.Add("btnGhost");
        btnCancel.Click += (_, _) => ModalDialogService.CloseCustomModal();

        var btnExportCsv = new Button { Content = "Xuất Excel (.csv)" };
        btnExportCsv.Classes.Add("btnTinted");
        btnExportCsv.Click += async (_, _) =>
        {
            var (ok, err, bytes, fileName) = await vm.ExportCsvReportAsync(GetSection(), GetDays());
            if (!ok || bytes == null)
            {
                await ModalDialogService.ShowErrorAsync("Lỗi xuất báo cáo", err ?? "Không thể tải file CSV.");
                return;
            }

            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;

            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Lưu Báo Cáo Excel (.csv)",
                SuggestedFileName = fileName ?? "DeskPilot-Report.csv",
                DefaultExtension = "csv",
                FileTypeChoices = new[] { new FilePickerFileType("CSV / Excel") { Patterns = new[] { "*.csv" } } }
            });
            if (file == null) return;

            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(bytes);
            ModalDialogService.CloseCustomModal();
            await ModalDialogService.ShowSuccessAsync("Xuất thành công", $"Đã lưu file báo cáo '{file.Name}' (UTF-8 chuẩn tiếng Việt Excel).");
        };

        var btnExportPdf = new Button { Content = "Báo cáo In / PDF" };
        btnExportPdf.Classes.Add("btnPrimary");
        btnExportPdf.Click += async (_, _) =>
        {
            var (ok, err, bytes, fileName) = await vm.ExportHtmlReportAsync(GetDays());
            if (!ok || bytes == null)
            {
                await ModalDialogService.ShowErrorAsync("Lỗi xuất báo cáo", err ?? "Không thể tạo báo cáo in PDF.");
                return;
            }

            var tempPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), fileName ?? $"DeskPilot-BaoCao-{DateTime.Now:yyyyMMdd-HHmm}.html");
            await File.WriteAllBytesAsync(tempPath, bytes);
            ModalDialogService.CloseCustomModal();

            try
            {
                Process.Start(new ProcessStartInfo { FileName = tempPath, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                await ModalDialogService.ShowErrorAsync("Không thể mở trình duyệt", ex.Message);
            }
        };

        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(new TextBlock { Text = "Xuất Báo Cáo Tổng Hợp IT", FontSize = 17, FontWeight = FontWeight.Bold });
        stack.Children.Add(new TextBlock
        {
            Text = "Xuất dữ liệu Ticket (kèm MTTR), Thiết bị, Mượn trả và Audit Logs ra Excel (.csv) hoặc bản in A4 lưu PDF.",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#64748B")),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock { Text = "Kỳ báo cáo", FontSize = 12, FontWeight = FontWeight.SemiBold });
        stack.Children.Add(cmbPeriod);
        stack.Children.Add(new TextBlock { Text = "Phạm vi dữ liệu (khi xuất Excel/CSV)", FontSize = 12, FontWeight = FontWeight.SemiBold });
        stack.Children.Add(cmbSection);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0)
        };
        actions.Children.Add(btnCancel);
        actions.Children.Add(btnExportCsv);
        actions.Children.Add(btnExportPdf);
        stack.Children.Add(actions);

        ModalDialogService.ShowCustomModal(new Border
        {
            Width = 480,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(16),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            Child = stack
        });
    }
}
