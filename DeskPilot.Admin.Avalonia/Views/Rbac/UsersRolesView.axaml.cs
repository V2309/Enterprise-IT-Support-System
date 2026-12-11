using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class UsersRolesView : UserControl
{
    private DashboardViewModel? Vm => DataContext as DashboardViewModel;

    public UsersRolesView()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) =>
        {
            if (Vm != null)
            {
                await Vm.LoadRbacDataAsync();
            }
        };
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.LoadRbacDataAsync();
    }

    private void TabUsers_Click(object? sender, RoutedEventArgs e)
    {
        UsersPanel.IsVisible = true;
        RolesPanel.IsVisible = false;
        BtnAddUser.IsVisible = Vm?.CanManageUsers ?? false;
        BtnAddRole.IsVisible = false;
        TabUsersBtn.Classes.Set("btnPrimary", true);
        TabUsersBtn.Classes.Set("btnGhost", false);
        TabRolesBtn.Classes.Set("btnPrimary", false);
        TabRolesBtn.Classes.Set("btnGhost", true);
    }

    private void TabRoles_Click(object? sender, RoutedEventArgs e)
    {
        UsersPanel.IsVisible = false;
        RolesPanel.IsVisible = true;
        BtnAddUser.IsVisible = false;
        BtnAddRole.IsVisible = Vm?.CanManageRoles ?? false;
        TabRolesBtn.Classes.Set("btnPrimary", true);
        TabRolesBtn.Classes.Set("btnGhost", false);
        TabUsersBtn.Classes.Set("btnPrimary", false);
        TabUsersBtn.Classes.Set("btnGhost", true);
    }

    // ==================== USER DIALOG ====================

    private void BtnAddUser_Click(object? sender, RoutedEventArgs e) => OpenUserEditor(null);

    private void BtnEditUser_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is UserDto user)
        {
            OpenUserEditor(user);
        }
    }

    private void OpenUserEditor(UserDto? existing)
    {
        var vm = Vm;
        if (vm == null) return;

        var isEdit = existing != null;
        var txtUsername = new TextBox { Text = existing?.Username ?? "", IsEnabled = !isEdit, PlaceholderText = "vd: tech01" };
        var txtFullName = new TextBox { Text = existing?.FullName ?? "", PlaceholderText = "Nguyễn Văn A" };
        var txtEmail = new TextBox { Text = existing?.Email ?? "", PlaceholderText = "tech01@company.com" };
        var txtPassword = new TextBox
        {
            PasswordChar = '•',
            PlaceholderText = isEdit ? "Để trống nếu không đổi mật khẩu" : "Tối thiểu 6 ký tự"
        };
        var chkActive = new CheckBox { Content = "Tài khoản đang hoạt động", IsChecked = existing?.IsActive ?? true };

        var roleChecks = new List<(Guid RoleId, CheckBox Box)>();
        var rolesStack = new StackPanel { Spacing = 6 };
        foreach (var role in vm.RbacRoles)
        {
            var cb = new CheckBox
            {
                Content = $"{role.Name} — {role.Description}",
                IsChecked = existing?.RoleIds.Contains(role.Id) ?? false
            };
            roleChecks.Add((role.Id, cb));
            rolesStack.Children.Add(cb);
        }

        var specialtyChecks = new List<(string Category, CheckBox Box)>();
        var specialtiesWrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var cat in TicketCategories.All)
        {
            var cb = new CheckBox
            {
                Content = TicketCategories.GetDisplayName(cat),
                Margin = new Thickness(0, 2, 14, 2),
                IsChecked = existing?.Specialties.Contains(cat, StringComparer.OrdinalIgnoreCase) ?? false
            };
            specialtyChecks.Add((cat, cb));
            specialtiesWrap.Children.Add(cb);
        }

        var errorText = new TextBlock
        {
            Foreground = Brushes.Crimson,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };

        var btnSave = new Button { Content = isEdit ? "Lưu thay đổi" : "Tạo tài khoản" };
        btnSave.Classes.Add("btnPrimary");
        var btnCancel = new Button { Content = "Hủy" };
        btnCancel.Classes.Add("btnGhost");

        btnCancel.Click += (_, _) => ModalDialogService.CloseCustomModal();
        btnSave.Click += async (_, _) =>
        {
            errorText.IsVisible = false;
            var selectedRoleIds = roleChecks.Where(x => x.Box.IsChecked == true).Select(x => x.RoleId).ToList();
            var selectedSpecialties = specialtyChecks.Where(x => x.Box.IsChecked == true).Select(x => x.Category).ToList();

            (bool Success, string? ErrorMessage) result;
            if (isEdit && existing != null)
            {
                result = await vm.UpdateUserAsync(existing.Id, new UpdateUserRequest
                {
                    FullName = txtFullName.Text?.Trim() ?? "",
                    Email = txtEmail.Text?.Trim() ?? "",
                    IsActive = chkActive.IsChecked == true,
                    NewPassword = string.IsNullOrWhiteSpace(txtPassword.Text) ? null : txtPassword.Text,
                    RoleIds = selectedRoleIds,
                    Specialties = selectedSpecialties
                });
            }
            else
            {
                result = await vm.CreateUserAsync(new CreateUserRequest
                {
                    Username = txtUsername.Text?.Trim() ?? "",
                    FullName = txtFullName.Text?.Trim() ?? "",
                    Email = txtEmail.Text?.Trim() ?? "",
                    Password = txtPassword.Text ?? "",
                    IsActive = chkActive.IsChecked == true,
                    RoleIds = selectedRoleIds,
                    Specialties = selectedSpecialties
                });
            }

            if (result.Success)
            {
                ModalDialogService.CloseCustomModal();
            }
            else
            {
                errorText.Text = result.ErrorMessage ?? "Có lỗi xảy ra.";
                errorText.IsVisible = true;
            }
        };

        var form = new StackPanel { Spacing = 10 };
        form.Children.Add(new TextBlock
        {
            Text = isEdit ? $"Chỉnh sửa tài khoản: {existing!.Username}" : "Thêm tài khoản mới",
            FontSize = 17,
            FontWeight = FontWeight.Bold
        });
        form.Children.Add(new TextBlock { Text = "Tên đăng nhập", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(txtUsername);
        form.Children.Add(new TextBlock { Text = "Họ tên", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(txtFullName);
        form.Children.Add(new TextBlock { Text = "Email", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(txtEmail);
        form.Children.Add(new TextBlock { Text = isEdit ? "Mật khẩu mới (tùy chọn)" : "Mật khẩu", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(txtPassword);
        form.Children.Add(chkActive);
        form.Children.Add(new TextBlock { Text = "Gán vai trò (có thể chọn nhiều)", FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
        form.Children.Add(new ScrollViewer { MaxHeight = 130, Content = rolesStack });
        form.Children.Add(new TextBlock { Text = "Chuyên môn xử lý Ticket (dùng cho Auto-Assign)", FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
        form.Children.Add(specialtiesWrap);
        form.Children.Add(errorText);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 10, 0, 0)
        };
        actions.Children.Add(btnCancel);
        actions.Children.Add(btnSave);
        form.Children.Add(actions);

        var card = new Border
        {
            Width = 480,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(14),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            Child = form
        };

        ModalDialogService.ShowCustomModal(card);
    }

    private async void BtnDeleteUser_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || sender is not Button btn || btn.Tag is not UserDto user) return;

        var confirmed = await ModalDialogService.ShowConfirmAsync(
            "Xóa tài khoản",
            $"Bạn có chắc chắn muốn xóa tài khoản '{user.Username}' ({user.FullName})?");
        if (!confirmed) return;

        var (ok, err) = await Vm.DeleteUserAsync(user.Id);
        if (!ok)
        {
            await ModalDialogService.ShowErrorAsync("Không thể xóa", err ?? "Đã xảy ra lỗi.");
        }
    }

    // ==================== ROLE DIALOG ====================

    private void BtnAddRole_Click(object? sender, RoutedEventArgs e) => OpenRoleEditor(null);

    private void BtnEditRole_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is RoleDto role)
        {
            OpenRoleEditor(role);
        }
    }

    private void OpenRoleEditor(RoleDto? existing)
    {
        var vm = Vm;
        if (vm == null) return;

        var isEdit = existing != null;
        var txtName = new TextBox
        {
            Text = existing?.Name ?? "",
            IsEnabled = !(existing?.IsSystem ?? false),
            PlaceholderText = "vd: AssetManager"
        };
        var txtDesc = new TextBox
        {
            Text = existing?.Description ?? "",
            PlaceholderText = "Mô tả phạm vi công việc của vai trò này"
        };

        var permChecks = new List<(string Code, CheckBox Box)>();
        var permsStack = new StackPanel { Spacing = 6 };
        foreach (var group in vm.PermissionDefinitions.GroupBy(p => p.Group))
        {
            permsStack.Children.Add(new TextBlock
            {
                Text = group.Key.ToUpperInvariant(),
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                Foreground = new SolidColorBrush(Color.Parse("#64748B")),
                Margin = new Thickness(0, 6, 0, 2)
            });

            foreach (var perm in group)
            {
                var cb = new CheckBox
                {
                    Content = $"{perm.Name} ({perm.Code})",
                    IsChecked = existing?.Permissions.Contains(perm.Code, StringComparer.OrdinalIgnoreCase) ?? false
                };
                ToolTip.SetTip(cb, perm.Description);
                permChecks.Add((perm.Code, cb));
                permsStack.Children.Add(cb);
            }
        }

        var errorText = new TextBlock
        {
            Foreground = Brushes.Crimson,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            IsVisible = false
        };

        var btnSave = new Button { Content = isEdit ? "Lưu cấu hình quyền" : "Tạo vai trò" };
        btnSave.Classes.Add("btnPrimary");
        var btnCancel = new Button { Content = "Hủy" };
        btnCancel.Classes.Add("btnGhost");

        btnCancel.Click += (_, _) => ModalDialogService.CloseCustomModal();
        btnSave.Click += async (_, _) =>
        {
            errorText.IsVisible = false;
            var selectedPerms = permChecks.Where(x => x.Box.IsChecked == true).Select(x => x.Code).ToList();
            var req = new RoleUpsertRequest
            {
                Name = txtName.Text?.Trim() ?? "",
                Description = txtDesc.Text?.Trim() ?? "",
                Permissions = selectedPerms
            };

            var result = isEdit && existing != null
                ? await vm.UpdateRoleAsync(existing.Id, req)
                : await vm.CreateRoleAsync(req);

            if (result.Success)
            {
                ModalDialogService.CloseCustomModal();
            }
            else
            {
                errorText.Text = result.ErrorMessage ?? "Có lỗi xảy ra.";
                errorText.IsVisible = true;
            }
        };

        var form = new StackPanel { Spacing = 10 };
        form.Children.Add(new TextBlock
        {
            Text = isEdit ? $"Cấu hình vai trò: {existing!.Name}" : "Tạo vai trò tùy chỉnh mới",
            FontSize = 17,
            FontWeight = FontWeight.Bold
        });
        form.Children.Add(new TextBlock { Text = "Tên vai trò", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(txtName);
        form.Children.Add(new TextBlock { Text = "Mô tả", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(txtDesc);
        form.Children.Add(new TextBlock { Text = "Danh sách quyền chi tiết", FontSize = 12, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
        form.Children.Add(new ScrollViewer { MaxHeight = 280, Content = permsStack });
        form.Children.Add(errorText);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 10, 0, 0)
        };
        actions.Children.Add(btnCancel);
        actions.Children.Add(btnSave);
        form.Children.Add(actions);

        var card = new Border
        {
            Width = 540,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(14),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            Child = form
        };

        ModalDialogService.ShowCustomModal(card);
    }

    private async void BtnDeleteRole_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || sender is not Button btn || btn.Tag is not RoleDto role) return;

        var confirmed = await ModalDialogService.ShowConfirmAsync(
            "Xóa vai trò",
            $"Bạn có chắc chắn muốn xóa vai trò '{role.Name}'?");
        if (!confirmed) return;

        var (ok, err) = await Vm.DeleteRoleAsync(role.Id);
        if (!ok)
        {
            await ModalDialogService.ShowErrorAsync("Không thể xóa", err ?? "Đã xảy ra lỗi.");
        }
    }
}
