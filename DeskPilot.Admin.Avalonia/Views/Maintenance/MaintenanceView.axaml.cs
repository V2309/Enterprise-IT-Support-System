using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Admin.Avalonia.Views.Maintenance.Dialogs;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class MaintenanceView : UserControl
{
    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public MaintenanceView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (ViewModel != null)
            {
                await ViewModel.LoadMaintenanceSchedulesAsync();
                if (ViewModel.Devices.Count == 0)
                {
                    await ViewModel.LoadDevicesAsync();
                }
            }
        };
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null) await ViewModel.LoadMaintenanceSchedulesAsync();
    }

    private async void BtnRunReminders_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var (ok, err, data) = await ViewModel.RunMaintenanceRemindersAsync();
        if (ok && data != null)
        {
            await ModalDialogService.ShowSuccessAsync("Hoàn tất quét nhắc lịch", data.Summary);
        }
        else
        {
            await ModalDialogService.ShowErrorAsync("Không thể quét nhắc lịch", err ?? "Đã xảy ra lỗi.");
        }
    }

    private async void BtnFilter_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        string? dept = ComboBoxHelper.GetSelectedContent(CmbDepartment);
        if (dept == "Tất cả phòng ban") dept = null;

        string? status = ComboBoxHelper.GetSelectedTagOrContent(CmbStatus);
        if (status == "Tất cả trạng thái") status = null;

        bool? isOverdue = ChkOverdueOnly.IsChecked == true ? true : null;
        string? search = string.IsNullOrWhiteSpace(TxtSearch.Text) ? null : TxtSearch.Text.Trim();

        await ViewModel.LoadMaintenanceSchedulesAsync(status, dept, null, search, isOverdue);
    }

    private void BtnAddMaintenance_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ModalDialogService.ShowCustomModal(new MaintenanceEditDialog(ViewModel, ViewModel.Devices));
    }

    private void BtnEditRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var item = (sender as Button)?.DataContext is MaintenanceRow r ? r.Item : (sender as Button)?.DataContext as MaintenanceScheduleDto;
        if (item != null)
        {
            ModalDialogService.ShowCustomModal(new MaintenanceEditDialog(ViewModel, ViewModel.Devices, item));
        }
    }

    private async void BtnDeleteRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var item = (sender as Button)?.DataContext is MaintenanceRow r ? r.Item : (sender as Button)?.DataContext as MaintenanceScheduleDto;
        if (item != null)
        {
            bool ok = await ModalDialogService.ShowConfirmAsync(
                "Xác Nhận Xóa Kế Hoạch",
                $"Bạn có chắc chắn muốn xóa kế hoạch bảo trì '{item.Title}' không?",
                "Xóa", "Hủy");

            if (ok)
            {
                var (success, err) = await ViewModel.DeleteMaintenanceScheduleAsync(item.Id);
                if (success)
                    await ModalDialogService.ShowSuccessAsync("Thành công", "Đã xóa kế hoạch bảo trì.");
                else
                    await ModalDialogService.ShowErrorAsync("Lỗi", err ?? "Không thể xóa kế hoạch.");
            }
        }
    }

    private void BtnCompleteRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var item = (sender as Button)?.DataContext is MaintenanceRow r ? r.Item : (sender as Button)?.DataContext as MaintenanceScheduleDto;
        if (item != null)
        {
            ModalDialogService.ShowCustomModal(new MaintenanceCompleteDialog(ViewModel, item));
        }
    }

    private void ChkSelectAll_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not CheckBox chk) return;
        ViewModel.MaintenancePager.SetAllOnPageSelected(chk.IsChecked == true);
    }

    private async void BtnBulkDelete_Click(object? sender, System.EventArgs e)
    {
        if (ViewModel == null || ViewModel.MaintenancePager.SelectedCount == 0) return;
        int count = ViewModel.MaintenancePager.SelectedCount;
        bool ok = await ModalDialogService.ShowConfirmAsync(
            "Xóa nhiều kế hoạch bảo trì",
            $"Bạn có chắc chắn muốn xóa {count} kế hoạch bảo trì đã chọn không?",
            "Xóa tất cả", "Hủy");

        if (!ok) return;
        var (successCount, failCount, lastErr) = await ViewModel.BulkDeleteMaintenanceAsync();
        if (failCount == 0)
            await ModalDialogService.ShowSuccessAsync("Thành công", $"Đã xóa {successCount} kế hoạch bảo trì.");
        else
            await ModalDialogService.ShowWarningAsync("Hoàn tất một phần", $"Đã xóa {successCount}, lỗi {failCount}.\n{lastErr}");
    }
}
