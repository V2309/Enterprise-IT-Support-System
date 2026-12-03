using Avalonia.Controls;
using Avalonia.Interactivity;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class TicketsView : UserControl
{
    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public TicketsView()
    {
        InitializeComponent();
    }

    private async void BtnResolveTicket_Click(object? sender, RoutedEventArgs e)
    {
        var ticket = (sender as Button)?.DataContext is TicketRow r ? r.Item : (sender as Button)?.DataContext as TicketDto;
        if (ticket != null && ViewModel != null)
        {
            var confirm = await ModalDialogService.ShowConfirmAsync(
                "Xác Nhận Đóng Phiếu",
                $"Bạn có chắc chắn đã xử lý xong sự cố cho máy {ticket.MachineName} ({ticket.UserName})?",
                "Đóng Phiếu", "Hủy");

            if (confirm)
            {
                await ViewModel.ResolveTicketAsync(ticket.Id);
            }
        }
    }

    private void ChkSelectAll_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null || sender is not CheckBox chk) return;
        ViewModel.TicketsPager.SetAllOnPageSelected(chk.IsChecked == true);
    }

    private async void BtnBulkResolve_Click(object? sender, System.EventArgs e)
    {
        if (ViewModel == null || ViewModel.TicketsPager.SelectedCount == 0) return;
        int count = ViewModel.TicketsPager.SelectedCount;
        var confirm = await ModalDialogService.ShowConfirmAsync(
            "Hoàn tất nhiều phiếu hỗ trợ",
            $"Bạn có chắc chắn muốn đóng {count} phiếu hỗ trợ đã chọn không?",
            "Hoàn tất tất cả", "Hủy");

        if (!confirm) return;
        int resolved = await ViewModel.BulkResolveTicketsAsync();
        await ModalDialogService.ShowSuccessAsync("Thành công", $"Đã hoàn tất {resolved} phiếu hỗ trợ.");
    }
}
