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
using DeskPilot.Admin.Avalonia.Views.Tools.Dialogs;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class ToolsView : UserControl
{
    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public ToolsView()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            if (ViewModel != null)
            {
                await ViewModel.LoadToolsAsync();
            }
        };
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null) await ViewModel.LoadToolsAsync();
    }

    private async void BtnFilter_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;

        string? cat = ComboBoxHelper.GetSelectedContent(CmbCategory);
        if (cat == "Tất cả danh mục") cat = null;

        bool? active = null;
        var statusStr = ComboBoxHelper.GetSelectedContent(CmbStatus);
        if (statusStr == "Đang kích hoạt") active = true;
        else if (statusStr == "Đã vô hiệu hóa") active = false;

        string? search = string.IsNullOrWhiteSpace(TxtSearch.Text) ? null : TxtSearch.Text.Trim();

        await ViewModel.LoadToolsAsync(cat, active, search);
    }

    private void BtnAddTool_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ModalDialogService.ShowCustomModal(new ToolEditDialog(ViewModel));
    }

    private async void BtnDownloadTemplate_Click(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider == null) return;

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Lưu file mẫu Import Công cụ",
            SuggestedFileName = "tools-template.csv",
            DefaultExtension = "csv",
            FileTypeChoices = new[] { new FilePickerFileType("CSV File") { Patterns = new[] { "*.csv" } } }
        });

        if (file == null) return;
        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream, new UTF8Encoding(true));
        await writer.WriteAsync(CsvImportParser.GetSampleToolsCsv());
        await ModalDialogService.ShowSuccessAsync("Đã lưu file mẫu", "Bạn có thể mở file CSV bằng Excel hoặc Notepad để điền danh sách công cụ.");
    }

    private async void BtnImportTools_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn file CSV hoặc JSON danh sách Công cụ",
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
            var items = CsvImportParser.ParseToolsFile(path);
            if (items.Count == 0)
            {
                await ModalDialogService.ShowWarningAsync("File trống", "Không tìm thấy dòng dữ liệu hợp lệ nào trong file.");
                return;
            }

            var (success, err, result) = await ViewModel.ImportToolsAsync(items);
            if (!success || result == null)
            {
                await ModalDialogService.ShowErrorAsync("Lỗi Import", err ?? "Không thể import danh sách công cụ.");
                return;
            }

            var detail = result.Errors.Count > 0
                ? "\n\nChi tiết:\n" + string.Join("\n", result.Errors.Take(6)) + (result.Errors.Count > 6 ? $"\n...và {result.Errors.Count - 6} dòng khác." : "")
                : string.Empty;

            await ModalDialogService.ShowInfoAsync(
                "Kết quả Import Công cụ",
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
        var tool = (sender as Button)?.DataContext is ToolRow r ? r.Item : (sender as Button)?.DataContext as ToolDto;
        if (tool != null)
        {
            ModalDialogService.ShowCustomModal(new ToolEditDialog(ViewModel, tool));
        }
    }

    private async void BtnDeleteRow_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var tool = (sender as Button)?.DataContext is ToolRow r ? r.Item : (sender as Button)?.DataContext as ToolDto;
        if (tool != null)
        {
            bool ok = await ModalDialogService.ShowConfirmAsync(
                "Xác Nhận Xóa Công Cụ",
                $"Bạn có chắc chắn muốn xóa công cụ '{tool.Code} - {tool.Name}' không?",
                "Xóa", "Hủy");

            if (ok)
            {
                var (success, err) = await ViewModel.DeleteToolAsync(tool.Id);
                if (success)
                    await ModalDialogService.ShowSuccessAsync("Thành công", $"Đã xóa công cụ '{tool.Code}'.");
                else
                    await ModalDialogService.ShowErrorAsync("Lỗi", err ?? "Không thể xóa công cụ.");
            }
        }
    }

    private void ChkSelectAll_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not CheckBox chk) return;
        ViewModel.ToolsPager.SetAllOnPageSelected(chk.IsChecked == true);
    }

    private async void BtnBulkDelete_Click(object? sender, EventArgs e)
    {
        if (ViewModel == null || ViewModel.ToolsPager.SelectedCount == 0) return;
        int count = ViewModel.ToolsPager.SelectedCount;
        bool ok = await ModalDialogService.ShowConfirmAsync(
            "Xóa nhiều công cụ",
            $"Bạn có chắc chắn muốn xóa {count} công cụ đã chọn không?",
            "Xóa tất cả", "Hủy");

        if (!ok) return;
        var (successCount, failCount, lastErr) = await ViewModel.BulkDeleteToolsAsync();
        if (failCount == 0)
            await ModalDialogService.ShowSuccessAsync("Thành công", $"Đã xóa {successCount} công cụ.");
        else
            await ModalDialogService.ShowWarningAsync("Hoàn tất một phần", $"Đã xóa {successCount} công cụ, lỗi {failCount} công cụ.\n{lastErr}");
    }
}
