using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Maintenance.Dialogs;

public partial class MaintenanceEditDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly Guid? _editingScheduleId;

    public MaintenanceEditDialog()
    {
        InitializeComponent();
    }

    public MaintenanceEditDialog(DashboardViewModel viewModel, IEnumerable<DeviceDto> devices, MaintenanceScheduleDto? item = null) : this()
    {
        _viewModel = viewModel;
        ModalDevice.ItemsSource = devices;

        if (item == null)
        {
            _editingScheduleId = null;
            TxtModalTitle.Text = "Lập Kế Hoạch Bảo Trì Mới";
            ModalTitle.Text = "";
            ModalChecklist.Text = "";
            ModalTechnician.Text = _viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : "IT Support";
            ModalScheduledDate.SelectedDate = DateTime.Now.AddDays(7);
            ModalDevice.SelectedItem = null;

            ComboBoxHelper.SelectByContent(ModalDepartment, "Kế toán");
            ComboBoxHelper.SelectByTag(ModalType, "HardwareCleaning");
            ComboBoxHelper.SelectByTag(ModalFrequency, "Quarterly");
            ComboBoxHelper.SelectByTag(ModalStatus, "Planned");
        }
        else
        {
            _editingScheduleId = item.Id;
            TxtModalTitle.Text = $"Cập Nhật Kế Hoạch: {item.Title}";
            ModalTitle.Text = item.Title;
            ModalChecklist.Text = item.ChecklistNotes ?? "";
            ModalTechnician.Text = item.AssignedTechnician;
            ModalScheduledDate.SelectedDate = item.ScheduledDate;
            ModalDevice.SelectedItem = item.DeviceId.HasValue
                ? devices.FirstOrDefault(d => d.Id == item.DeviceId.Value)
                : null;

            ComboBoxHelper.SelectByContent(ModalDepartment, item.Department ?? "Kế toán");
            ComboBoxHelper.SelectByTag(ModalType, item.MaintenanceType);
            ComboBoxHelper.SelectByTag(ModalFrequency, item.Frequency);
            ComboBoxHelper.SelectByTag(ModalStatus, item.Status);
        }
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private async void BtnSave_Click(object? sender, RoutedEventArgs e)
    {
        string title = ModalTitle.Text?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(title))
        {
            await ModalDialogService.ShowWarningAsync("Thiếu thông tin", "Vui lòng nhập Tiêu đề kế hoạch bảo trì.");
            return;
        }

        var selectedDevice = ModalDevice.SelectedItem as DeviceDto;
        var req = new MaintenanceScheduleUpsertRequest
        {
            Title = title,
            DeviceId = selectedDevice?.Id,
            Department = ComboBoxHelper.GetSelectedContent(ModalDepartment),
            MaintenanceType = ComboBoxHelper.GetSelectedTagOrContent(ModalType) ?? "FullInspection",
            Frequency = ComboBoxHelper.GetSelectedTagOrContent(ModalFrequency) ?? "Quarterly",
            ScheduledDate = ModalScheduledDate.SelectedDate ?? DateTime.UtcNow.AddDays(7),
            AssignedTechnician = string.IsNullOrWhiteSpace(ModalTechnician.Text)
                ? (_viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : "IT Support")
                : ModalTechnician.Text.Trim(),
            Status = ComboBoxHelper.GetSelectedTagOrContent(ModalStatus) ?? "Planned",
            ChecklistNotes = string.IsNullOrWhiteSpace(ModalChecklist.Text) ? null : ModalChecklist.Text.Trim()
        };

        var (success, err) = await _viewModel.SaveMaintenanceScheduleAsync(_editingScheduleId, req);
        if (success)
        {
            ModalDialogService.CloseCustomModal();
            await ModalDialogService.ShowSuccessAsync("Thành công",
                _editingScheduleId.HasValue ? "Đã cập nhật kế hoạch bảo trì." : "Đã tạo kế hoạch bảo trì mới.");
        }
        else
        {
            await ModalDialogService.ShowErrorAsync("Lỗi", err ?? "Không thể lưu kế hoạch bảo trì.");
        }
    }
}
