using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.DeviceBorrow.Dialogs;

public partial class DeviceBorrowReturnDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly Guid _recordId;

    public DeviceBorrowReturnDialog()
    {
        InitializeComponent();
    }

    public DeviceBorrowReturnDialog(DashboardViewModel viewModel, DeviceBorrowRecordDto record) : this()
    {
        _viewModel = viewModel;
        _recordId = record.Id;

        TxtReturnDeviceInfo.Text = $"{record.DeviceName} ({record.DeviceCode})";
        TxtReturnBorrowerInfo.Text = $"Người mượn: {record.BorrowerName} - {record.BorrowerDepartment}";
        TxtReturnCondition.Text = "Hoạt động tốt, nguyên vẹn, đầy đủ phụ kiện";
        TxtReceivedBy.Text = _viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : "IT Staff";
        TxtReturnNotes.Text = "";
        CmbDeviceNextStatus.SelectedIndex = 0;
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private async void BtnConfirmReturn_Click(object? sender, RoutedEventArgs e)
    {
        string nextStatus = "InStock";
        var selectedItem = ComboBoxHelper.GetSelectedContent(CmbDeviceNextStatus);
        if (selectedItem != null)
        {
            if (selectedItem.StartsWith("Maintenance", StringComparison.Ordinal)) nextStatus = "Maintenance";
            else if (selectedItem.StartsWith("Broken", StringComparison.Ordinal)) nextStatus = "Broken";
        }

        var req = new ReturnDeviceRequest
        {
            ActualReturnDate = DateTime.UtcNow,
            ReturnCondition = string.IsNullOrWhiteSpace(TxtReturnCondition.Text) ? "Bình thường" : TxtReturnCondition.Text.Trim(),
            ReceivedBy = string.IsNullOrWhiteSpace(TxtReceivedBy.Text)
                ? (_viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : "IT Staff")
                : TxtReceivedBy.Text.Trim(),
            DeviceNextStatus = nextStatus,
            Notes = TxtReturnNotes.Text?.Trim()
        };

        var (success, err) = await _viewModel.ReturnDeviceBorrowAsync(_recordId, req);
        if (success)
        {
            ModalDialogService.CloseCustomModal();
            await ModalDialogService.ShowSuccessAsync("Thành công", "Đã nhận trả thiết bị và cập nhật lại kho.");
        }
        else
        {
            await ModalDialogService.ShowErrorAsync("Lỗi nhận trả", err ?? "Không thể nhận trả thiết bị.");
        }
    }
}
