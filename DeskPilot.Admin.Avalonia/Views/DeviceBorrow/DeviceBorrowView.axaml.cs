using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Admin.Avalonia.Views.DeviceBorrow.Dialogs;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class DeviceBorrowView : UserControl
{
    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public DeviceBorrowView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (ViewModel != null)
            {
                await ViewModel.LoadDeviceBorrowsAsync();
            }
        };
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null) await ViewModel.LoadDeviceBorrowsAsync();
    }

    private void BtnOpenWebPortal_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "http://localhost:3000/borrow",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Không thể mở web portal: {ex.Message}");
        }
    }

    private async void BtnFilter_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        string? status = ComboBoxHelper.GetSelectedContent(CmbStatus);
        bool? overdueOnly = null;
        if (status == "Tất cả trạng thái") status = null;
        else if (status == "Quá hạn")
        {
            status = null;
            overdueOnly = true;
        }
        else if (status == "Đang mượn") status = "Borrowing";
        else if (status == "Đã trả") status = "Returned";

        string? dept = ComboBoxHelper.GetSelectedContent(CmbDepartment);
        if (dept == "Tất cả phòng ban") dept = null;

        string? search = string.IsNullOrWhiteSpace(TxtSearch.Text) ? null : TxtSearch.Text.Trim();

        await ViewModel.LoadDeviceBorrowsAsync(status, dept, overdueOnly, search);
    }

    private void BtnReturnRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var record = (sender as Button)?.DataContext is BorrowRow r ? r.Item : (sender as Button)?.DataContext as DeviceBorrowRecordDto;
        if (record != null && record.CanReturn)
        {
            ModalDialogService.ShowCustomModal(new DeviceBorrowReturnDialog(ViewModel, record));
        }
    }

    private async void BtnDeleteRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var record = (sender as Button)?.DataContext is BorrowRow r ? r.Item : (sender as Button)?.DataContext as DeviceBorrowRecordDto;
        if (record != null)
        {
            bool ok = await ModalDialogService.ShowConfirmAsync(
                "Xác Nhận Xóa Phiếu Mượn",
                $"Bạn có chắc chắn muốn xóa bản ghi mượn '{record.DeviceCode} - {record.BorrowerName}' không?",
                "Xóa", "Hủy");

            if (ok)
            {
                var (success, err) = await ViewModel.DeleteDeviceBorrowAsync(record.Id);
                if (success)
                    await ModalDialogService.ShowSuccessAsync("Thành công", $"Đã xóa phiếu mượn thiết bị '{record.DeviceCode}'.");
                else
                    await ModalDialogService.ShowErrorAsync("Lỗi", err ?? "Không thể xóa phiếu mượn.");
            }
        }
    }

    private void ChkSelectAll_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not CheckBox chk) return;
        ViewModel.DeviceBorrowsPager.SetAllOnPageSelected(chk.IsChecked == true);
    }

    private async void BtnBulkDelete_Click(object? sender, System.EventArgs e)
    {
        if (ViewModel == null || ViewModel.DeviceBorrowsPager.SelectedCount == 0) return;
        int count = ViewModel.DeviceBorrowsPager.SelectedCount;
        bool ok = await ModalDialogService.ShowConfirmAsync(
            "Xóa nhiều phiếu mượn",
            $"Bạn có chắc chắn muốn xóa {count} phiếu mượn đã chọn không?",
            "Xóa tất cả", "Hủy");

        if (!ok) return;
        var (successCount, failCount, lastErr) = await ViewModel.BulkDeleteDeviceBorrowsAsync();
        if (failCount == 0)
            await ModalDialogService.ShowSuccessAsync("Thành công", $"Đã xóa {successCount} phiếu mượn.");
        else
            await ModalDialogService.ShowWarningAsync("Hoàn tất một phần", $"Đã xóa {successCount}, lỗi {failCount}.\n{lastErr}");
    }
}
