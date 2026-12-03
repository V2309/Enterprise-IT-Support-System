using System;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Admin.Avalonia.Views.Devices.Dialogs;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class DevicesView : UserControl
{
    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public DevicesView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (ViewModel != null)
            {
                await ViewModel.LoadDevicesAsync();
            }
        };
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null) await ViewModel.LoadDevicesAsync();
    }

    private async void BtnFilter_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        string? dept = ComboBoxHelper.GetSelectedContent(CmbDepartment);
        if (dept == "Tất cả phòng ban") dept = null;

        string? type = ComboBoxHelper.GetSelectedContent(CmbType);
        if (type == "Tất cả loại") type = null;

        string? status = ComboBoxHelper.GetSelectedContent(CmbStatus);
        if (status == "Tất cả trạng thái") status = null;

        string? search = string.IsNullOrWhiteSpace(TxtSearch.Text) ? null : TxtSearch.Text.Trim();

        await ViewModel.LoadDevicesAsync(dept, status, type, search);
    }

    private void BtnAddDevice_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ModalDialogService.ShowCustomModal(new DeviceEditDialog(ViewModel));
    }

    private async void BtnDownloadTemplate_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider == null) return;

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Lưu file mẫu Import Thiết bị",
            SuggestedFileName = "devices-template.csv",
            DefaultExtension = "csv",
            FileTypeChoices = new[] { new FilePickerFileType("CSV File") { Patterns = new[] { "*.csv" } } }
        });

        if (file == null) return;
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(true));
        await writer.WriteAsync(CsvImportParser.GetSampleDevicesCsv());
        await ModalDialogService.ShowSuccessAsync("Đã lưu file mẫu", "Bạn có thể mở file CSV bằng Excel hoặc Notepad để điền danh sách thiết bị.");
    }

    private async void BtnImportDevices_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn file CSV hoặc JSON danh sách Thiết bị",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("CSV / JSON") { Patterns = new[] { "*.csv", "*.json" } }
            }
        });

        if (files.Count == 0) return;

        try
        {
            var path = files[0].Path.LocalPath;
            var items = CsvImportParser.ParseDevicesFile(path);
            if (items.Count == 0)
            {
                await ModalDialogService.ShowWarningAsync("File trống", "Không tìm thấy dòng dữ liệu hợp lệ nào trong file.");
                return;
            }

            var (success, err, result) = await ViewModel.ImportDevicesAsync(items);
            if (!success || result == null)
            {
                await ModalDialogService.ShowErrorAsync("Lỗi Import", err ?? "Không thể import danh sách thiết bị.");
                return;
            }

            var detail = result.Errors.Count > 0
                ? "\n\nChi tiết:\n" + string.Join("\n", result.Errors.Take(6)) + (result.Errors.Count > 6 ? $"\n...và {result.Errors.Count - 6} dòng khác." : "")
                : string.Empty;

            await ModalDialogService.ShowInfoAsync(
                "Kết quả Import Thiết bị",
                $"Tổng số dòng: {result.TotalCount}\nThành công: {result.ImportedCount}\nBỏ qua (trùng mã): {result.SkippedCount}\nLỗi: {result.FailedCount}{detail}");
        }
        catch (Exception ex)
        {
            await ModalDialogService.ShowErrorAsync("Lỗi đọc file", ex.Message);
        }
    }

    private void BtnEditRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var device = (sender as Button)?.DataContext is DeviceRow r ? r.Item : (sender as Button)?.DataContext as DeviceDto;
        if (device != null)
        {
            ModalDialogService.ShowCustomModal(new DeviceEditDialog(ViewModel, device));
        }
    }

    private async void BtnDeleteRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var device = (sender as Button)?.DataContext is DeviceRow r ? r.Item : (sender as Button)?.DataContext as DeviceDto;
        if (device != null)
        {
            bool ok = await ModalDialogService.ShowConfirmAsync(
                "Xác Nhận Xóa Thiết Bị",
                $"Bạn có chắc chắn muốn xóa thiết bị '{device.DeviceCode} - {device.Name}' không?",
                "Xóa", "Hủy");

            if (ok)
            {
                var (success, err) = await ViewModel.DeleteDeviceAsync(device.Id);
                if (success)
                    await ModalDialogService.ShowSuccessAsync("Thành công", $"Đã xóa thiết bị '{device.DeviceCode}'.");
                else
                    await ModalDialogService.ShowErrorAsync("Lỗi", err ?? "Không thể xóa thiết bị.");
            }
        }
    }

    private void ChkSelectAll_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not CheckBox chk) return;
        ViewModel.DevicesPager.SetAllOnPageSelected(chk.IsChecked == true);
    }

    private async void BtnBulkDelete_Click(object? sender, EventArgs e)
    {
        if (ViewModel == null || ViewModel.DevicesPager.SelectedCount == 0) return;
        int count = ViewModel.DevicesPager.SelectedCount;
        bool ok = await ModalDialogService.ShowConfirmAsync(
            "Xóa nhiều thiết bị",
            $"Bạn có chắc chắn muốn xóa {count} thiết bị đã chọn không?",
            "Xóa tất cả", "Hủy");

        if (!ok) return;
        var (successCount, failCount, lastErr) = await ViewModel.BulkDeleteDevicesAsync();
        if (failCount == 0)
            await ModalDialogService.ShowSuccessAsync("Thành công", $"Đã xóa {successCount} thiết bị.");
        else
            await ModalDialogService.ShowWarningAsync("Hoàn tất một phần", $"Đã xóa {successCount} thiết bị, lỗi {failCount} thiết bị.\n{lastErr}");
    }
}
