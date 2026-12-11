using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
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

    private static readonly HttpClient QrHttp = new() { Timeout = TimeSpan.FromSeconds(15) };

    private async void BtnShowQr_Click(object? sender, RoutedEventArgs e)
    {
        var device = (sender as Button)?.DataContext is DeviceRow r ? r.Item : (sender as Button)?.DataContext as DeviceDto;
        if (device == null) return;

        var webBaseUrl = Environment.GetEnvironmentVariable("DESKPILOT_WEB_URL")?.TrimEnd('/') ?? "http://localhost:3000";
        var deviceUrl = $"{webBaseUrl}/device/{Uri.EscapeDataString(device.DeviceCode)}";
        var qrApiUrl = $"https://api.qrserver.com/v1/create-qr-code/?size=280x280&margin=12&data={Uri.EscapeDataString(deviceUrl)}";

        byte[]? pngBytes = null;
        var qrImage = new Image { Width = 240, Height = 240, Stretch = Stretch.Uniform };
        var statusText = new TextBlock
        {
            Text = "Đang tạo mã QR...",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.Parse("#64748B")),
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var btnClose = new Button { Content = "Đóng" };
        btnClose.Classes.Add("btnGhost");
        btnClose.Click += (_, _) => ModalDialogService.CloseCustomModal();

        var btnOpen = new Button { Content = "Mở trang QR" };
        btnOpen.Classes.Add("btnTinted");
        btnOpen.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo { FileName = deviceUrl, UseShellExecute = true }); } catch { }
        };

        var btnSave = new Button { Content = "Tải ảnh PNG", IsEnabled = false };
        btnSave.Classes.Add("btnPrimary");
        btnSave.Click += async (_, _) =>
        {
            if (pngBytes == null) return;
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel?.StorageProvider == null) return;
            var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Lưu mã QR thiết bị",
                SuggestedFileName = $"QR-{device.DeviceCode}.png",
                DefaultExtension = "png",
                FileTypeChoices = new[] { new FilePickerFileType("PNG Image") { Patterns = new[] { "*.png" } } }
            });
            if (file == null) return;
            await using var stream = await file.OpenWriteAsync();
            await stream.WriteAsync(pngBytes);
            await ModalDialogService.ShowSuccessAsync("Đã lưu mã QR", $"Đã lưu file QR-{device.DeviceCode}.png để in dán lên thiết bị.");
        };

        var stack = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = $"Mã QR Thiết Bị — {device.DeviceCode}",
            FontSize = 16.5,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        stack.Children.Add(new TextBlock
        {
            Text = $"{device.Name} • {device.DeviceType}",
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.Parse("#475569")),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        stack.Children.Add(new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(12),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            Child = qrImage
        });
        stack.Children.Add(statusText);
        stack.Children.Add(new TextBlock
        {
            Text = deviceUrl,
            FontSize = 11,
            Foreground = new SolidColorBrush(Color.Parse("#2563EB")),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 360
        });

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 8,
            Margin = new Thickness(0, 6, 0, 0)
        };
        actions.Children.Add(btnClose);
        actions.Children.Add(btnOpen);
        actions.Children.Add(btnSave);
        stack.Children.Add(actions);

        ModalDialogService.ShowCustomModal(new Border
        {
            Width = 420,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(16),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            Child = stack
        });

        try
        {
            pngBytes = await QrHttp.GetByteArrayAsync(qrApiUrl);
            using var ms = new MemoryStream(pngBytes);
            qrImage.Source = new Bitmap(ms);
            statusText.Text = "Quét bằng điện thoại để xem thông tin, mượn hoặc báo hỏng thiết bị.";
            btnSave.IsEnabled = true;
        }
        catch
        {
            statusText.Text = "Không tải được ảnh QR (kiểm tra kết nối Internet). Bạn vẫn có thể mở link bên dưới.";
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
