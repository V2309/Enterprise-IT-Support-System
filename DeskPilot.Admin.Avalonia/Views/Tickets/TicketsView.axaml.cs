using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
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
        AttachedToVisualTree += async (_, _) =>
        {
            if (ViewModel != null && ViewModel.RbacUsers.Count == 0 && ViewModel.CanAccessRbacTab)
            {
                await ViewModel.LoadRbacDataAsync();
            }
        };
    }

    private void Filter_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (ViewModel == null) return;
        if (CmbPriorityFilter?.SelectedItem is ComboBoxItem pItem && pItem.Tag is string p)
            ViewModel.TicketPriorityFilter = p;
        if (CmbCategoryFilter?.SelectedItem is ComboBoxItem cItem && cItem.Tag is string c)
            ViewModel.TicketCategoryFilter = c;
        if (CmbSlaFilter?.SelectedItem is ComboBoxItem sItem && sItem.Tag is string s)
            ViewModel.TicketSlaFilter = s;
    }

    private async void BtnEditTicketTriage_Click(object? sender, RoutedEventArgs e)
    {
        var ticket = (sender as Button)?.DataContext is TicketRow r ? r.Item : (sender as Button)?.DataContext as TicketDto;
        var vm = ViewModel;
        if (ticket == null || vm == null) return;

        if (vm.RbacUsers.Count == 0 && vm.CanManageUsers)
        {
            await vm.LoadRbacDataAsync();
        }

        var cmbPriority = new ComboBox
        {
            ItemsSource = TicketPriorityLevels.All,
            SelectedItem = ticket.Priority,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var cmbCategory = new ComboBox
        {
            ItemsSource = TicketCategories.All,
            SelectedItem = ticket.Category,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var chkRecalcSla = new CheckBox
        {
            Content = "Tính lại hạn SLA theo mức độ ưu tiên mới",
            IsChecked = true
        };

        // Danh sách kỹ thuật viên có thể gán
        var assigneeItems = new List<(Guid? Id, string Label)> { (null, "(Chưa phân công)") };
        foreach (var u in vm.RbacUsers.Where(u => u.IsActive))
        {
            var label = string.IsNullOrWhiteSpace(u.FullName) ? u.Username : $"{u.FullName} ({u.SpecialtiesDisplay})";
            assigneeItems.Add((u.Id, label));
        }
        if (vm.CurrentUser != null && !assigneeItems.Any(x => x.Id == vm.CurrentUser.Id))
        {
            assigneeItems.Add((vm.CurrentUser.Id, $"{vm.CurrentUser.FullName} (Tôi)"));
        }

        var cmbAssignee = new ComboBox
        {
            ItemsSource = assigneeItems.Select(x => x.Label).ToList(),
            SelectedIndex = Math.Max(0, assigneeItems.FindIndex(x => x.Id == ticket.AssignedToUserId)),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var errorText = new TextBlock { Foreground = Brushes.Crimson, FontSize = 12, IsVisible = false, TextWrapping = TextWrapping.Wrap };

        var btnCancel = new Button { Content = "Hủy" };
        btnCancel.Classes.Add("btnGhost");
        btnCancel.Click += (_, _) => ModalDialogService.CloseCustomModal();

        var btnSave = new Button { Content = "Lưu cập nhật" };
        btnSave.Classes.Add("btnPrimary");
        btnSave.Click += async (_, _) =>
        {
            errorText.IsVisible = false;
            var newPriority = cmbPriority.SelectedItem?.ToString() ?? ticket.Priority;
            var newCategory = cmbCategory.SelectedItem?.ToString() ?? ticket.Category;

            var triageRes = await vm.UpdateTicketTriageAsync(ticket.Id, new UpdateTicketTriageRequest
            {
                Priority = newPriority,
                Category = newCategory,
                RecalculateSla = chkRecalcSla.IsChecked == true
            });

            if (!triageRes.Success)
            {
                errorText.Text = triageRes.ErrorMessage ?? "Không thể cập nhật phân loại.";
                errorText.IsVisible = true;
                return;
            }

            var selectedIdx = Math.Clamp(cmbAssignee.SelectedIndex, 0, assigneeItems.Count - 1);
            var selectedUserId = assigneeItems[selectedIdx].Id;
            if (selectedUserId != ticket.AssignedToUserId)
            {
                var assignRes = await vm.AssignTicketAsync(ticket.Id, selectedUserId);
                if (!assignRes.Success)
                {
                    errorText.Text = assignRes.ErrorMessage ?? "Không thể gán người phụ trách.";
                    errorText.IsVisible = true;
                    return;
                }
            }

            ModalDialogService.CloseCustomModal();
        };

        var form = new StackPanel { Spacing = 10 };
        form.Children.Add(new TextBlock
        {
            Text = $"Phân loại & Phân công Ticket #{ticket.Id}",
            FontSize = 16.5,
            FontWeight = FontWeight.Bold
        });
        form.Children.Add(new TextBlock
        {
            Text = $"Máy: {ticket.MachineName} · User: {ticket.UserName}",
            FontSize = 12,
            Foreground = Brush.Parse("#64748B")
        });
        form.Children.Add(new TextBlock { Text = "Mức độ ưu tiên (Priority)", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(cmbPriority);
        form.Children.Add(new TextBlock { Text = "Phân loại lỗi (Category)", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(cmbCategory);
        form.Children.Add(chkRecalcSla);
        form.Children.Add(new TextBlock { Text = "Kỹ thuật viên phụ trách", FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 4, 0, 0) });
        form.Children.Add(cmbAssignee);
        form.Children.Add(errorText);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        actions.Children.Add(btnCancel);
        actions.Children.Add(btnSave);
        form.Children.Add(actions);

        ModalDialogService.ShowCustomModal(new Border
        {
            Width = 440,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(14),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            Child = form
        });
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

    private void BtnTabActiveTickets_Click(object? sender, RoutedEventArgs e)
    {
        PanelActiveTickets.IsVisible = true;
        PanelCsatRatings.IsVisible = false;
        TicketFilterBar.IsVisible = true;
        BtnTabActiveTickets.Classes.Set("btnPrimary", true);
        BtnTabActiveTickets.Classes.Set("btnGhost", false);
        BtnTabCsatRatings.Classes.Set("btnPrimary", false);
        BtnTabCsatRatings.Classes.Set("btnGhost", true);
    }

    private async void BtnTabCsatRatings_Click(object? sender, RoutedEventArgs e)
    {
        PanelActiveTickets.IsVisible = false;
        PanelCsatRatings.IsVisible = true;
        TicketFilterBar.IsVisible = false;
        BtnTabActiveTickets.Classes.Set("btnPrimary", false);
        BtnTabActiveTickets.Classes.Set("btnGhost", true);
        BtnTabCsatRatings.Classes.Set("btnPrimary", true);
        BtnTabCsatRatings.Classes.Set("btnGhost", false);

        if (ViewModel != null)
        {
            await ViewModel.LoadCsatSummaryAsync();
        }
    }
}
