using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Admin.Avalonia.Views.Knowledge.Dialogs;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class KnowledgeBaseView : UserControl
{
    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public KnowledgeBaseView()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) =>
        {
            if (ViewModel != null && ViewModel.KnowledgeArticles.Count == 0)
            {
                await ViewModel.LoadKnowledgeArticlesAsync();
            }
        };
    }

    private string? GetSelectedFilterCategory()
    {
        if (CmbFilterCategory?.SelectedItem is ComboBoxItem item && item.Tag is string tag && tag != "All")
        {
            return tag;
        }
        return null;
    }

    private async Task ReloadFilteredAsync()
    {
        if (ViewModel == null) return;
        await ViewModel.LoadKnowledgeArticlesAsync(
            category: GetSelectedFilterCategory(),
            search: TxtSearch?.Text?.Trim());
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e) => await ReloadFilteredAsync();

    private async void TxtSearch_TextChanged(object? sender, TextChangedEventArgs e) => await ReloadFilteredAsync();

    private async void CmbFilterCategory_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) await ReloadFilteredAsync();
    }

    private void BtnAddArticle_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ModalDialogService.ShowCustomModal(new KnowledgeEditDialog(ViewModel));
    }

    private void BtnEdit_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is Button { DataContext: KnowledgeArticleDto article })
        {
            ModalDialogService.ShowCustomModal(new KnowledgeEditDialog(ViewModel, article));
        }
    }

    private async void BtnDelete_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is not Button { DataContext: KnowledgeArticleDto article }) return;

        bool ok = await ModalDialogService.ShowConfirmAsync(
            "Xóa Tài Liệu Kiến Thức",
            $"Bạn có chắc chắn muốn xóa tài liệu \"{article.Title}\" khỏi Kho Kiến thức RAG không?",
            "Xóa", "Hủy");

        if (!ok) return;

        var (success, error) = await ViewModel.DeleteKnowledgeArticleAsync(article.Id);
        if (!success)
        {
            await ModalDialogService.ShowErrorAsync("Không Thể Xóa", error ?? "Lỗi không xác định.");
        }
    }

    private async void BtnImportFile_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn file tài liệu Markdown (.md) hoặc Văn bản (.txt)",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Tài liệu văn bản / Markdown") { Patterns = new[] { "*.md", "*.txt" } }
            }
        });

        if (files.Count == 0) return;

        int imported = 0;
        foreach (var file in files)
        {
            try
            {
                await using var stream = await file.OpenReadAsync();
                using var reader = new StreamReader(stream);
                var content = (await reader.ReadToEndAsync()).Trim();
                if (string.IsNullOrWhiteSpace(content)) continue;

                var title = ExtractTitleFromMarkdown(content, Path.GetFileNameWithoutExtension(file.Name));
                var req = new KnowledgeArticleUpsertRequest
                {
                    Title = title,
                    Category = "General",
                    Tags = $"{title}, {Path.GetFileNameWithoutExtension(file.Name).Replace('-', ' ').Replace('_', ' ')}",
                    Content = content,
                    Author = Environment.UserName,
                    IsActive = true
                };

                var (ok, _) = await ViewModel.SaveKnowledgeArticleAsync(null, req);
                if (ok) imported++;
            }
            catch
            {
                // Bỏ qua file đọc lỗi
            }
        }

        await ModalDialogService.ShowSuccessAsync(
            "Import Tài Liệu RAG",
            $"Đã nhập và lập chỉ mục thành công {imported}/{files.Count} tài liệu vào Kho Kiến thức IT.");
    }

    private async void BtnTestRag_Click(object? sender, RoutedEventArgs e) => await RunRagTestAsync();

    private async void TxtRagTestQuery_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await RunRagTestAsync();
        }
    }

    private async Task RunRagTestAsync()
    {
        if (ViewModel == null) return;
        var q = TxtRagTestQuery.Text?.Trim();
        if (string.IsNullOrWhiteSpace(q)) return;

        BtnTestRag.IsEnabled = false;
        RagAnswerCard.IsVisible = false;
        RagThinkingBanner.IsVisible = true;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        TxtRagThinkingTitle.Text = "Thinking... (0.0s)";
        TxtRagThinkingDetail.Text = "• Bước 1: Tạo Vector Embedding & truy xuất tài liệu nội bộ khớp nhất...";
        TxtRagTestMeta.Text = "Đang xử lý RAG...";

        var thinkingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        thinkingTimer.Tick += (_, _) =>
        {
            double sec = sw.Elapsed.TotalSeconds;
            TxtRagThinkingTitle.Text = $"Thinking... ({sec:0.0}s)";
            if (sec >= 1.2)
            {
                TxtRagThinkingDetail.Text =
                    "• Bước 1: Đã truy xuất Kho Kiến thức (Hybrid RAG)\n" +
                    "• Bước 2: Đang gọi AI Model (ưu tiên OpenAI → fallback Gemini 2.5) để tổng hợp câu trả lời...";
            }
        };
        thinkingTimer.Start();

        try
        {
            var (success, error, response) = await ViewModel.AskKnowledgeRagAsync(q, topK: 3);
            if (!success || response == null)
            {
                TxtRagTestMeta.Text = $"Lỗi truy xuất RAG: {error ?? "Không nhận được phản hồi"}";
                RagAnswerCard.IsVisible = false;
                return;
            }

            RagAnswerBody.Content = MarkdownRenderer.BuildPanel(response.Answer);
            TxtRagAnswerBadge.Text = response.LatencyMs > 0
                ? $"{response.ModelUsed} • {response.LatencyMs} ms"
                : (string.IsNullOrWhiteSpace(response.ModelUsed) ? "Hybrid RAG" : response.ModelUsed);

            if (response.PipelineLogs is { Count: > 0 })
            {
                TxtRagPipelineLogs.Text = string.Join("\n", response.PipelineLogs);
                RagPipelineLogBox.IsVisible = true;
            }
            else
            {
                RagPipelineLogBox.IsVisible = false;
            }

            RagResultsControl.ItemsSource = response.Citations;
            RagCitationsSection.IsVisible = response.Citations.Count > 0;
            RagAnswerCard.IsVisible = true;

            TxtRagTestMeta.Text = response.Citations.Count > 0
                ? $"Hoàn tất trong {response.LatencyMs} ms • Model: {response.ModelUsed}"
                : "Không tìm thấy tài liệu khớp";
        }
        catch (Exception ex)
        {
            TxtRagTestMeta.Text = $"Lỗi truy xuất: {ex.Message}";
            RagAnswerCard.IsVisible = false;
        }
        finally
        {
            thinkingTimer.Stop();
            RagThinkingBanner.IsVisible = false;
            BtnTestRag.IsEnabled = true;
        }
    }

    private static string ExtractTitleFromMarkdown(string content, string fallback)
    {
        using var reader = new StringReader(content);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                var heading = trimmed[2..].Trim();
                if (heading.Length > 0) return heading;
            }
            if (trimmed.Length > 0) break;
        }
        return fallback;
    }
}
