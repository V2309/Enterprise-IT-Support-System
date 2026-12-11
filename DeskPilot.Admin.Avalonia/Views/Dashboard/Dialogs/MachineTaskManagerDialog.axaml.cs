using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Dialogs;

public partial class MachineTaskManagerDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly MachineStatusDto _machine = null!;

    public MachineTaskManagerDialog()
    {
        InitializeComponent();
    }

    public MachineTaskManagerDialog(DashboardViewModel viewModel, MachineStatusDto machine) : this()
    {
        _viewModel = viewModel;
        _machine = machine;

        RefreshData();

        AttachedToVisualTree += (_, _) =>
        {
            _viewModel.OnMetricsHistoryUpdated -= OnMetricsUpdated;
            _viewModel.OnMetricsHistoryUpdated += OnMetricsUpdated;
            _viewModel.OnCommandFeedback -= OnCommandFeedback;
            _viewModel.OnCommandFeedback += OnCommandFeedback;
        };

        DetachedFromVisualTree += (_, _) =>
        {
            _viewModel.OnMetricsHistoryUpdated -= OnMetricsUpdated;
            _viewModel.OnCommandFeedback -= OnCommandFeedback;
        };
    }

    private void OnMetricsUpdated(string machineName)
    {
        if (_machine.MachineName.Equals(machineName, StringComparison.OrdinalIgnoreCase))
        {
            Dispatcher.UIThread.Invoke(RefreshData);
        }
    }

    private void OnCommandFeedback(string machineName, string commandName, bool isSuccess, string message)
    {
        if (!_machine.MachineName.Equals(machineName, StringComparison.OrdinalIgnoreCase)) return;

        Dispatcher.UIThread.Invoke(() =>
        {
            ShowBanner(
                isSuccess
                    ? $"✓ {RemoteCommands.GetDisplayName(commandName)}: {message}"
                    : $"✗ {RemoteCommands.GetDisplayName(commandName)}: {message}",
                isSuccess ? "#ECFDF5" : "#FEF2F2",
                isSuccess ? "#A7F3D0" : "#FECACA",
                isSuccess ? "#047857" : "#DC2626");
        });
    }

    private void RefreshData()
    {
        TxtMachineTitle.Text = $"Task Manager: {_machine.MachineName}";
        TxtMachineSummary.Text =
            $"Nhân viên: {_machine.UserName} • CPU: {_machine.CpuUsagePercent:0.#}% • " +
            $"RAM: {_machine.RamUsagePercent:0.#}% ({_machine.UsedRamGB:0.0}/{_machine.TotalRamGB:0.0} GB) • " +
            $"Ổ C trống: {_machine.FreeDiskSpaceGB:0.0} GB • Spooler: {_machine.SpoolerStatus}";

        BadgeOnline.IsVisible = _machine.IsOnline;
        BadgeOffline.IsVisible = !_machine.IsOnline;
        UpdateCriticalButtonUi();

        var processes = _machine.TopProcesses ?? new List<ProcessInfoDto>();
        bool hasProcesses = processes.Count > 0;

        EmptyProcessPanel.IsVisible = !hasProcesses;
        ProcessScrollViewer.IsVisible = hasProcesses;
        ProcessItemsControl.ItemsSource = processes.ToList();
    }

    private void UpdateCriticalButtonUi()
    {
        BtnToggleCritical.Content = _machine.IsCritical ? "★ Máy quan trọng" : "☆ Máy thường";
        BtnToggleCritical.Classes.Set("btnTinted", _machine.IsCritical);
        BtnToggleCritical.Classes.Set("btnGhost", !_machine.IsCritical);
    }

    private async void BtnToggleCritical_Click(object? sender, RoutedEventArgs e)
    {
        var next = !_machine.IsCritical;
        var (ok, err) = await _viewModel.SetMachineCriticalAsync(_machine.MachineName, next);
        if (ok)
        {
            _machine.IsCritical = next;
            UpdateCriticalButtonUi();
            ShowBanner(
                next
                    ? $"★ Đã đánh dấu {_machine.MachineName} là máy quan trọng (sẽ gửi Email cảnh báo ngay khi Offline)."
                    : $"Đã bỏ đánh dấu máy quan trọng cho {_machine.MachineName}.",
                "#EFF6FF", "#BFDBFE", "#1D4ED8");
        }
        else
        {
            await ModalDialogService.ShowErrorAsync("Lỗi cập nhật", err ?? "Không thể cập nhật trạng thái máy quan trọng.");
        }
    }

    private void BtnClose_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private void BtnOpenMetrics_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.ShowCustomModal(new MachineMetricsDialog(_viewModel, _machine));

    private async void BtnRequestScreenshot_Click(object? sender, RoutedEventArgs e)
    {
        if (!_machine.IsOnline)
        {
            await ModalDialogService.ShowWarningAsync("Máy Trạm Offline", $"Máy {_machine.MachineName} hiện đang offline, không thể yêu cầu chụp màn hình.");
            return;
        }

        bool confirmed = await ModalDialogService.ShowConfirmAsync(
            "Yêu Cầu Chụp Màn Hình (Có Xin Phép)",
            $"Gửi yêu cầu chụp màn hình tới máy '{_machine.MachineName}' ({_machine.UserName})?\nNhân viên sẽ thấy hộp thoại xác nhận và chỉ chụp khi bấm Đồng ý.",
            "Gửi yêu cầu", "Hủy");

        if (!confirmed) return;

        ShowBanner(
            $"⏳ Đang chờ nhân viên trên {_machine.MachineName} xác nhận đồng ý chụp màn hình...",
            "#EFF6FF", "#BFDBFE", "#1D4ED8");

        await _viewModel.RequestRemoteScreenshotAsync(_machine.MachineName, "Kiểm tra lỗi hiển thị trên màn hình máy trạm");
    }

    private Task ConfirmAndSendAsync(string commandName, string confirmTitle, string confirmDetail, string actionBtn = "Thực thi")
        => ExecuteWithConfirmationAsync(commandName, confirmTitle, confirmDetail, actionBtn);

    private async Task ExecuteWithConfirmationAsync(string commandName, string confirmTitle, string confirmDetail, string actionBtn)
    {
        if (!_machine.IsOnline)
        {
            await ModalDialogService.ShowWarningAsync("Máy Trạm Offline", $"Máy {_machine.MachineName} hiện đang offline, không thể gửi lệnh từ xa.");
            return;
        }

        bool confirmed = await ModalDialogService.ShowConfirmAsync(confirmTitle, confirmDetail, actionBtn, "Hủy");
        if (!confirmed) return;

        ShowBanner(
            $"⏳ Đang gửi lệnh '{RemoteCommands.GetDisplayName(commandName)}' tới {_machine.MachineName}...",
            "#EFF6FF", "#BFDBFE", "#1D4ED8");

        await _viewModel.SendCommandAsync(_machine.MachineName, commandName);
    }

    private async void BtnRunSpooler_Click(object? sender, RoutedEventArgs e)
        => await ConfirmAndSendAsync(
            RemoteCommands.RestartSpooler,
            "Khởi Động Lại Print Spooler",
            $"Khởi động lại dịch vụ in ấn Print Spooler trên máy '{_machine.MachineName}'?",
            "Khởi động lại");

    private async void BtnRunFlushDns_Click(object? sender, RoutedEventArgs e)
        => await ConfirmAndSendAsync(
            RemoteCommands.FlushDns,
            "Làm Mới Bộ Nhớ Đệm DNS",
            $"Thực thi lệnh ipconfig /flushdns trên máy '{_machine.MachineName}'?",
            "Làm mới DNS");

    private async void BtnRunResetNetwork_Click(object? sender, RoutedEventArgs e)
        => await ConfirmAndSendAsync(
            RemoteCommands.ResetNetwork,
            "Làm Mới Kết Nối Mạng",
            $"Làm mới DNS, bộ đệm NetBIOS và đăng ký lại cấu hình mạng trên máy '{_machine.MachineName}'?",
            "Làm mới mạng");

    private async void BtnRunClearTemp_Click(object? sender, RoutedEventArgs e)
        => await ConfirmAndSendAsync(
            RemoteCommands.ClearTempFiles,
            "Dọn Dẹp File Tạm (%TEMP%)",
            $"Xóa các file tạm không còn sử dụng trong thư mục %TEMP% trên máy '{_machine.MachineName}' để giải phóng ổ C?",
            "Dọn rác ngay");

    private async void BtnKillProcess_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ProcessInfoDto proc }) return;
        if (proc.IsProtected) return;

        var cmd = RemoteCommands.FormatKillProcess(proc.Pid, proc.Name);
        await ConfirmAndSendAsync(
            cmd,
            "Buộc Dừng Tiến Trình Từ Xa",
            $"Bạn có chắc chắn muốn đóng tiến trình '{proc.Name}' (PID {proc.Pid} • RAM {proc.MemoryDisplay}) trên máy '{_machine.MachineName}'?\nLưu ý: Dữ liệu chưa lưu trong ứng dụng này của nhân viên có thể bị mất.",
            "Buộc dừng");
    }

    private void ShowBanner(string text, string bgHex, string borderHex, string fgHex)
    {
        TxtFeedback.Text = text;
        TxtFeedback.Foreground = Brush.Parse(fgHex);
        BannerFeedback.Background = Brush.Parse(bgHex);
        BannerFeedback.BorderBrush = Brush.Parse(borderHex);
        BannerFeedback.IsVisible = true;
    }
}
