using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Devices.Dialogs;

public partial class DeviceEditDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly Guid? _editingDeviceId;

    public DeviceEditDialog()
    {
        InitializeComponent();
    }

    public DeviceEditDialog(DashboardViewModel viewModel, DeviceDto? device = null) : this()
    {
        _viewModel = viewModel;

        if (device == null)
        {
            _editingDeviceId = null;
            TxtModalTitle.Text = "Thêm Thiết Bị Mới";
            ModalDeviceCode.Text = "";
            ModalName.Text = "";
            ModalAssignedTo.Text = "";
            ModalSerial.Text = "";
            ModalIp.Text = "";
            ModalSpecs.Text = "";

            ComboBoxHelper.SelectByContent(ModalType, "Computer");
            ComboBoxHelper.SelectByContent(ModalDepartment, "Kế toán");
            ComboBoxHelper.SelectByContent(ModalStatus, "InUse");
        }
        else
        {
            _editingDeviceId = device.Id;
            TxtModalTitle.Text = $"Cập Nhật Thiết Bị: {device.DeviceCode}";
            ModalDeviceCode.Text = device.DeviceCode;
            ModalName.Text = device.Name;
            ModalAssignedTo.Text = device.AssignedTo ?? "";
            ModalSerial.Text = device.SerialNumber ?? "";
            ModalIp.Text = device.IpAddress ?? "";
            ModalSpecs.Text = device.Specifications ?? "";

            ComboBoxHelper.SelectByContent(ModalType, device.DeviceType);
            ComboBoxHelper.SelectByContent(ModalDepartment, device.Department ?? "Kế toán");
            ComboBoxHelper.SelectByContent(ModalStatus, device.Status);
        }
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private async void BtnSave_Click(object? sender, RoutedEventArgs e)
    {
        string code = ModalDeviceCode.Text?.Trim() ?? "";
        string name = ModalName.Text?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
        {
            await ModalDialogService.ShowWarningAsync("Thiếu thông tin", "Vui lòng nhập Mã thiết bị và Tên thiết bị.");
            return;
        }

        var req = new DeviceUpsertRequest
        {
            DeviceCode = code,
            Name = name,
            DeviceType = ComboBoxHelper.GetSelectedContent(ModalType) ?? "Computer",
            Department = ComboBoxHelper.GetSelectedContent(ModalDepartment),
            AssignedTo = string.IsNullOrWhiteSpace(ModalAssignedTo.Text) ? null : ModalAssignedTo.Text.Trim(),
            Status = ComboBoxHelper.GetSelectedContent(ModalStatus) ?? "InUse",
            SerialNumber = string.IsNullOrWhiteSpace(ModalSerial.Text) ? null : ModalSerial.Text.Trim(),
            IpAddress = string.IsNullOrWhiteSpace(ModalIp.Text) ? null : ModalIp.Text.Trim(),
            Specifications = string.IsNullOrWhiteSpace(ModalSpecs.Text) ? null : ModalSpecs.Text.Trim()
        };

        var (success, err) = await _viewModel.SaveDeviceAsync(_editingDeviceId, req);
        if (success)
        {
            ModalDialogService.CloseCustomModal();
            await ModalDialogService.ShowSuccessAsync("Thành công",
                _editingDeviceId.HasValue ? "Đã cập nhật thông tin thiết bị." : "Đã thêm thiết bị mới thành công.");
        }
        else
        {
            await ModalDialogService.ShowErrorAsync("Lỗi", err ?? "Không thể lưu thiết bị.");
        }
    }
}
