using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Maintenance.Dialogs;

public partial class MaintenanceCompleteDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly Guid _scheduleId;

    public MaintenanceCompleteDialog()
    {
        InitializeComponent();
    }

    public MaintenanceCompleteDialog(DashboardViewModel viewModel, MaintenanceScheduleDto item) : this()
    {
        _viewModel = viewModel;
        _scheduleId = item.Id;

        TxtCompleteSubtitle.Text = $"Nghiệm thu: {item.Title}";
        CompletePerformedBy.Text = _viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : item.AssignedTechnician;
        CompleteResultSummary.Text = item.ResultSummary ?? "";
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private async void BtnSave_Click(object? sender, RoutedEventArgs e)
    {
        string summary = CompleteResultSummary.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(summary))
        {
            await ModalDialogService.ShowWarningAsync("Thiếu thông tin", "Vui lòng nhập kết quả nghiệm thu / đánh giá sau bảo trì.");
            return;
        }

        var req = new CompleteMaintenanceRequest
        {
            PerformedDate = DateTime.UtcNow,
            PerformedBy = string.IsNullOrWhiteSpace(CompletePerformedBy.Text)
                ? (_viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : "IT Support")
                : CompletePerformedBy.Text.Trim(),
            ResultSummary = summary
        };

        var (success, err) = await _viewModel.CompleteMaintenanceScheduleAsync(_scheduleId, req);
        if (success)
        {
            ModalDialogService.CloseCustomModal();
            await ModalDialogService.ShowSuccessAsync("Thành công", "Đã nghiệm thu hoàn tất kế hoạch bảo trì.");
        }
        else
        {
            await ModalDialogService.ShowErrorAsync("Lỗi", err ?? "Không thể lưu nghiệm thu.");
        }
    }
}
