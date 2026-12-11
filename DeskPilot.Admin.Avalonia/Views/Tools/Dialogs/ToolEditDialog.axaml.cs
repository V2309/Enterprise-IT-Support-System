using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Tools.Dialogs;

public partial class ToolEditDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly Guid? _editingToolId;

    public ToolEditDialog()
    {
        InitializeComponent();
    }

    public ToolEditDialog(DashboardViewModel viewModel, ToolDto? tool = null) : this()
    {
        _viewModel = viewModel;

        if (tool == null)
        {
            _editingToolId = null;
            TxtModalTitle.Text = "Thêm Công Cụ / Script Mới";
            ModalCode.Text = "";
            ModalName.Text = "";
            ModalDescription.Text = "";
            ModalCommand.Text = "";
            ModalParams.Text = "";
            ModalVersion.Text = "1.0.0";
            ModalAuthor.Text = _viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : "IT Admin";
            ModalIsActive.IsChecked = true;

            ComboBoxHelper.SelectByContent(ModalCategory, "System");
        }
        else
        {
            _editingToolId = tool.Id;
            TxtModalTitle.Text = $"Cập Nhật Công Cụ: {tool.Code}";
            ModalCode.Text = tool.Code;
            ModalName.Text = tool.Name;
            ModalDescription.Text = tool.Description;
            ModalCommand.Text = tool.CommandOrScript;
            ModalParams.Text = tool.DefaultParameters ?? "";
            ModalVersion.Text = tool.Version;
            ModalAuthor.Text = tool.Author;
            ModalIsActive.IsChecked = tool.IsActive;

            ComboBoxHelper.SelectByContent(ModalCategory, tool.Category);
        }
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private async void BtnSave_Click(object? sender, RoutedEventArgs e)
    {
        string code = ModalCode.Text?.Trim() ?? "";
        string name = ModalName.Text?.Trim() ?? "";
        string command = ModalCommand.Text?.Trim() ?? "";

        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(command))
        {
            await ModalDialogService.ShowWarningAsync("Thiếu thông tin", "Vui lòng nhập đầy đủ Mã công cụ, Tên công cụ và Lệnh/Script thực thi.");
            return;
        }

        var req = new ToolUpsertRequest
        {
            Code = code,
            Name = name,
            Category = ComboBoxHelper.GetSelectedContent(ModalCategory) ?? "System",
            Description = ModalDescription.Text?.Trim() ?? "",
            CommandOrScript = command,
            DefaultParameters = string.IsNullOrWhiteSpace(ModalParams.Text) ? null : ModalParams.Text.Trim(),
            Version = string.IsNullOrWhiteSpace(ModalVersion.Text) ? "1.0.0" : ModalVersion.Text.Trim(),
            Author = string.IsNullOrWhiteSpace(ModalAuthor.Text)
                ? (_viewModel.IsAuthenticated ? _viewModel.CurrentUserDisplayName : "IT Admin")
                : ModalAuthor.Text.Trim(),
            IsActive = ModalIsActive.IsChecked ?? true
        };

        var (success, err) = await _viewModel.SaveToolAsync(_editingToolId, req);
        if (success)
        {
            ModalDialogService.CloseCustomModal();
            await ModalDialogService.ShowSuccessAsync("Thành công",
                _editingToolId.HasValue ? "Đã cập nhật công cụ." : "Đã tạo công cụ mới thành công.");
        }
        else
        {
            await ModalDialogService.ShowErrorAsync("Lỗi", err ?? "Không thể lưu công cụ.");
        }
    }
}
