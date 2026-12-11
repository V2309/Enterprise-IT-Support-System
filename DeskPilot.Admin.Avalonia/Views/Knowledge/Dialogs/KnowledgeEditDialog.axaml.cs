using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Knowledge.Dialogs;

public partial class KnowledgeEditDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly Guid? _editingId;

    public KnowledgeEditDialog()
    {
        InitializeComponent();
    }

    public KnowledgeEditDialog(DashboardViewModel viewModel, KnowledgeArticleDto? existing = null) : this()
    {
        _viewModel = viewModel;
        _editingId = existing?.Id;

        if (existing != null)
        {
            TxtDialogTitle.Text = "Chỉnh Sửa Tài Liệu Kiến Thức IT";
            TxtTitle.Text = existing.Title;
            TxtTags.Text = existing.Tags;
            TxtContent.Text = existing.Content;
            ChkIsActive.IsChecked = existing.IsActive;
            SelectCategory(existing.Category);
        }
    }

    private void SelectCategory(string category)
    {
        for (int i = 0; i < CmbCategory.Items.Count; i++)
        {
            if (CmbCategory.Items[i] is ComboBoxItem item &&
                string.Equals(item.Tag?.ToString(), category, StringComparison.OrdinalIgnoreCase))
            {
                CmbCategory.SelectedIndex = i;
                return;
            }
        }
        CmbCategory.SelectedIndex = 0;
    }

    private string GetSelectedCategory()
    {
        if (CmbCategory.SelectedItem is ComboBoxItem item && item.Tag is string tag)
        {
            return tag;
        }
        return "General";
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private async void BtnSave_Click(object? sender, RoutedEventArgs e)
    {
        var title = TxtTitle.Text?.Trim() ?? string.Empty;
        var content = TxtContent.Text?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(content))
        {
            await ModalDialogService.ShowWarningAsync("Thiếu Thông Tin", "Vui lòng nhập đầy đủ Tiêu đề và Nội dung tài liệu.");
            return;
        }

        BtnSave.IsEnabled = false;
        BtnSave.Content = "Đang lập chỉ mục RAG...";

        try
        {
            var req = new KnowledgeArticleUpsertRequest
            {
                Title = title,
                Category = GetSelectedCategory(),
                Tags = TxtTags.Text?.Trim() ?? string.Empty,
                Content = content,
                Author = _viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : Environment.UserName,
                IsActive = ChkIsActive.IsChecked == true
            };

            var (success, error) = await _viewModel.SaveKnowledgeArticleAsync(_editingId, req);
            if (success)
            {
                ModalDialogService.CloseCustomModal();
                await ModalDialogService.ShowSuccessAsync(
                    "Đã Lưu Tài Liệu RAG",
                    $"Tài liệu \"{title}\" đã được lưu và lập chỉ mục cho AI Agent sẵn sàng tra cứu.");
            }
            else
            {
                await ModalDialogService.ShowErrorAsync("Lỗi Lưu Tài Liệu", error ?? "Không thể lưu tài liệu.");
            }
        }
        finally
        {
            BtnSave.IsEnabled = true;
            BtnSave.Content = "Lưu & Tạo chỉ mục RAG";
        }
    }
}
