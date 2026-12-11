using System;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Dashboard.Dialogs;

public partial class RemoteScreenshotViewerDialog : UserControl
{
    private readonly DashboardViewModel _viewModel = null!;
    private readonly RemoteScreenshotResponseDto _response = null!;

    public RemoteScreenshotViewerDialog()
    {
        InitializeComponent();
    }

    public RemoteScreenshotViewerDialog(DashboardViewModel viewModel, RemoteScreenshotResponseDto response) : this()
    {
        _viewModel = viewModel;
        _response = response;

        var localTime = response.RespondedAtUtc.Kind == DateTimeKind.Utc
            ? response.RespondedAtUtc.ToLocalTime()
            : response.RespondedAtUtc;

        TxtTitle.Text = $"Màn hình từ xa: {response.MachineName}";
        TxtMeta.Text = $"Nhân viên: {response.UserName} • Chụp lúc {localTime:HH:mm:ss dd/MM/yyyy} • Có xác nhận đồng ý";

        if (!string.IsNullOrWhiteSpace(response.ImageUrl))
        {
            ImageHelper.SetSourceUrl(ImgScreenshot, response.ImageUrl);
        }
    }

    private void BtnClose_Click(object? sender, RoutedEventArgs e)
        => ModalDialogService.CloseCustomModal();

    private void BtnOpenBrowser_Click(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_response.ImageUrl)) return;
        try
        {
            Process.Start(new ProcessStartInfo(_response.ImageUrl) { UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }

    private async void BtnRetake_Click(object? sender, RoutedEventArgs e)
    {
        ModalDialogService.CloseCustomModal();
        await _viewModel.RequestRemoteScreenshotAsync(_response.MachineName, "Yêu cầu chụp lại ảnh màn hình để kiểm tra lỗi");
    }
}
