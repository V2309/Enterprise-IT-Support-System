using System;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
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
        else if (status == "Chờ duyệt") status = "Pending";
        else if (status == "Đang mượn") status = "Borrowing";
        else if (status == "Đã trả") status = "Returned";
        else if (status == "Đã từ chối") status = "Rejected";

        string? dept = ComboBoxHelper.GetSelectedContent(CmbDepartment);
        if (dept == "Tất cả phòng ban") dept = null;

        string? search = string.IsNullOrWhiteSpace(TxtSearch.Text) ? null : TxtSearch.Text.Trim();

        await ViewModel.LoadDeviceBorrowsAsync(status, dept, overdueOnly, search);
    }

    private async void BtnApproveRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var record = (sender as Button)?.DataContext is BorrowRow r ? r.Item : (sender as Button)?.DataContext as DeviceBorrowRecordDto;
        if (record == null || !record.CanApproveOrReject) return;

        bool ok = await ModalDialogService.ShowConfirmAsync(
            "Duyệt & Bàn Giao Thiết Bị",
            $"Xác nhận duyệt yêu cầu mượn [{record.DeviceCode}] {record.DeviceName} cho {record.BorrowerName} ({record.BorrowerDepartment})?",
            "Duyệt bàn giao", "Hủy");
        if (!ok) return;

        var (success, err) = await ViewModel.ApproveDeviceBorrowAsync(record.Id);
        if (success)
            await ModalDialogService.ShowSuccessAsync("Đã duyệt bàn giao", $"Thiết bị '{record.DeviceCode}' đã chuyển sang trạng thái Đang mượn.");
        else
            await ModalDialogService.ShowErrorAsync("Không thể duyệt", err ?? "Đã xảy ra lỗi.");
    }

    private void BtnRejectRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var record = (sender as Button)?.DataContext is BorrowRow r ? r.Item : (sender as Button)?.DataContext as DeviceBorrowRecordDto;
        if (record == null || !record.CanApproveOrReject) return;

        var txtReason = new TextBox
        {
            PlaceholderText = "VD: Thiết bị đang ưu tiên cho phòng Kế toán / cần bảo trì...",
            Height = 76,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap
        };
        var errText = new TextBlock { Foreground = Brushes.Crimson, FontSize = 12, IsVisible = false };

        var btnCancel = new Button { Content = "Hủy" };
        btnCancel.Classes.Add("btnGhost");
        btnCancel.Click += (_, _) => ModalDialogService.CloseCustomModal();

        var btnConfirm = new Button { Content = "Xác nhận từ chối" };
        btnConfirm.Classes.Add("btnDanger");
        btnConfirm.Click += async (_, _) =>
        {
            var reason = txtReason.Text?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(reason))
            {
                errText.Text = "Vui lòng nhập lý do từ chối.";
                errText.IsVisible = true;
                return;
            }

            var (success, err) = await ViewModel.RejectDeviceBorrowAsync(record.Id, reason);
            if (success)
            {
                ModalDialogService.CloseCustomModal();
                await ModalDialogService.ShowInfoAsync("Đã từ chối phiếu mượn", $"Yêu cầu mượn '{record.DeviceCode}' của {record.BorrowerName} đã bị từ chối.");
            }
            else
            {
                errText.Text = err ?? "Không thể từ chối phiếu mượn.";
                errText.IsVisible = true;
            }
        };

        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(new TextBlock { Text = "Từ chối yêu cầu mượn thiết bị", FontSize = 16, FontWeight = FontWeight.Bold });
        stack.Children.Add(new TextBlock
        {
            Text = $"Thiết bị: [{record.DeviceCode}] {record.DeviceName} • Người yêu cầu: {record.BorrowerName}",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#64748B")),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock { Text = "Lý do từ chối (*)", FontSize = 12, FontWeight = FontWeight.SemiBold });
        stack.Children.Add(txtReason);
        stack.Children.Add(errText);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 8, 0, 0)
        };
        actions.Children.Add(btnCancel);
        actions.Children.Add(btnConfirm);
        stack.Children.Add(actions);

        ModalDialogService.ShowCustomModal(new Border
        {
            Width = 440,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(14),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            Child = stack
        });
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
