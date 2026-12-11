using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        public bool IsRbacActive => CurrentTab == "Rbac";

        private UserDto? _currentUser;
        public UserDto? CurrentUser
        {
            get => _currentUser;
            private set
            {
                _currentUser = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsAuthenticated));
                OnPropertyChanged(nameof(ShowLoginOverlay));
                OnPropertyChanged(nameof(CurrentUserDisplayName));
                OnPropertyChanged(nameof(CurrentUserRolesDisplay));
                OnPropertyChanged(nameof(CurrentUserInitials));
                OnPropertyChanged(nameof(CanViewDashboard));
                OnPropertyChanged(nameof(CanViewTickets));
                OnPropertyChanged(nameof(CanManageTickets));
                OnPropertyChanged(nameof(CanExecuteRemote));
                OnPropertyChanged(nameof(CanReplyChat));
                OnPropertyChanged(nameof(CanViewAssets));
                OnPropertyChanged(nameof(CanManageAssets));
                OnPropertyChanged(nameof(CanManageKnowledge));
                OnPropertyChanged(nameof(CanUseAiCopilot));
                OnPropertyChanged(nameof(CanManageUsers));
                OnPropertyChanged(nameof(CanManageRoles));
                OnPropertyChanged(nameof(CanManageAlerts));
                OnPropertyChanged(nameof(CanAccessRbacTab));
            }
        }

        public bool IsAuthenticated => CurrentUser != null;
        public bool ShowLoginOverlay => CurrentUser == null;

        public string CurrentUserDisplayName =>
            CurrentUser == null ? "Chưa đăng nhập" : (string.IsNullOrWhiteSpace(CurrentUser.FullName) ? CurrentUser.Username : CurrentUser.FullName);

        public string CurrentUserRolesDisplay =>
            CurrentUser == null ? "—" : CurrentUser.RolesDisplay;

        public string CurrentUserInitials
        {
            get
            {
                var name = CurrentUserDisplayName.Trim();
                if (string.IsNullOrEmpty(name)) return "IT";
                var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 2)
                    return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}";
                return name.Length >= 2 ? name[..2].ToUpperInvariant() : name.ToUpperInvariant();
            }
        }

        // Quyền chi tiết phục vụ ẩn/hiện UI theo RBAC
        public bool CanViewDashboard => CurrentUser?.HasPermission(Permissions.DashboardView) ?? false;
        public bool CanViewTickets => CurrentUser?.HasPermission(Permissions.TicketsView) ?? false;
        public bool CanManageTickets => CurrentUser?.HasPermission(Permissions.TicketsManage) ?? false;
        public bool CanExecuteRemote => CurrentUser?.HasPermission(Permissions.RemoteExecute) ?? false;
        public bool CanReplyChat => CurrentUser?.HasPermission(Permissions.ChatReply) ?? false;
        public bool CanViewAssets => CurrentUser?.HasPermission(Permissions.AssetsView) ?? false;
        public bool CanManageAssets => CurrentUser?.HasPermission(Permissions.AssetsManage) ?? false;
        public bool CanManageKnowledge => CurrentUser?.HasPermission(Permissions.KnowledgeManage) ?? false;
        public bool CanUseAiCopilot => CurrentUser?.HasPermission(Permissions.AiCopilot) ?? false;
        public bool CanManageUsers => CurrentUser?.HasPermission(Permissions.UsersManage) ?? false;
        public bool CanManageRoles => CurrentUser?.HasPermission(Permissions.RolesManage) ?? false;
        public bool CanManageAlerts => CurrentUser?.HasPermission(Permissions.AlertsManage) ?? false;
        public bool CanAccessRbacTab => CanManageUsers || CanManageRoles;

        public ObservableCollection<UserDto> RbacUsers { get; } = new();
        public ObservableCollection<RoleDto> RbacRoles { get; } = new();
        public ObservableCollection<PermissionDefinitionDto> PermissionDefinitions { get; } = new();

        public async Task<(bool Success, string? ErrorMessage)> LoginAsync(string username, string password, CancellationToken ct = default)
        {
            try
            {
                var (ok, err, resp) = await _apiClient.Auth.LoginAsync(new LoginRequest
                {
                    Username = username?.Trim() ?? string.Empty,
                    Password = password ?? string.Empty
                }, ct);

                if (!ok || resp == null)
                {
                    return (false, err ?? "Đăng nhập thất bại.");
                }

                _apiClient.SetBearerToken(resp.AccessToken);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    CurrentUser = resp.User;
                });

                await _hubService.RestartWithTokenAsync(resp.AccessToken);
                _ = LoadPostLoginDataAsync();
                return (true, null);
            }
            catch (Exception ex)
            {
                return (false, $"Không thể kết nối tới Server: {ex.Message}");
            }
        }

        private async Task LoadPostLoginDataAsync()
        {
            if (CanViewAssets || CanManageAssets)
            {
                _ = LoadDevicesAsync();
                _ = LoadToolsAsync();
                _ = LoadMaintenanceSchedulesAsync();
                _ = LoadDeviceBorrowsAsync();
            }

            if (CanManageKnowledge || CanViewDashboard)
            {
                _ = LoadKnowledgeArticlesAsync();
            }

            if (CanAccessRbacTab)
            {
                _ = LoadRbacDataAsync();
            }
        }

        public async Task LogoutAsync()
        {
            _apiClient.SetBearerToken(null);
            await _hubService.StopAsync();

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                CurrentUser = null;
                RbacUsers.Clear();
                RbacRoles.Clear();
            });
        }

        public async Task LoadRbacDataAsync(CancellationToken ct = default)
        {
            if (!CanAccessRbacTab) return;

            try
            {
                var perms = await _apiClient.Auth.GetPermissionsAsync(ct);
                var roles = await _apiClient.Auth.GetRolesAsync(ct);
                var users = CanManageUsers ? await _apiClient.Auth.GetUsersAsync(ct) : new List<UserDto>();

                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    PermissionDefinitions.Clear();
                    foreach (var p in perms) PermissionDefinitions.Add(p);

                    RbacRoles.Clear();
                    foreach (var r in roles) RbacRoles.Add(r);

                    RbacUsers.Clear();
                    foreach (var u in users) RbacUsers.Add(u);
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[RBAC] Lỗi tải dữ liệu phân quyền: {ex.Message}");
            }
        }

        public async Task<(bool Success, string? ErrorMessage)> CreateUserAsync(CreateUserRequest req, CancellationToken ct = default)
        {
            var (ok, err, _) = await _apiClient.Auth.CreateUserAsync(req, ct);
            if (ok) await LoadRbacDataAsync(ct);
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> UpdateUserAsync(Guid id, UpdateUserRequest req, CancellationToken ct = default)
        {
            var (ok, err, _) = await _apiClient.Auth.UpdateUserAsync(id, req, ct);
            if (ok) await LoadRbacDataAsync(ct);
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> DeleteUserAsync(Guid id, CancellationToken ct = default)
        {
            var (ok, err) = await _apiClient.Auth.DeleteUserAsync(id, ct);
            if (ok) await LoadRbacDataAsync(ct);
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> CreateRoleAsync(RoleUpsertRequest req, CancellationToken ct = default)
        {
            var (ok, err, _) = await _apiClient.Auth.CreateRoleAsync(req, ct);
            if (ok) await LoadRbacDataAsync(ct);
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> UpdateRoleAsync(Guid id, RoleUpsertRequest req, CancellationToken ct = default)
        {
            var (ok, err, _) = await _apiClient.Auth.UpdateRoleAsync(id, req, ct);
            if (ok) await LoadRbacDataAsync(ct);
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> DeleteRoleAsync(Guid id, CancellationToken ct = default)
        {
            var (ok, err) = await _apiClient.Auth.DeleteRoleAsync(id, ct);
            if (ok) await LoadRbacDataAsync(ct);
            return (ok, err);
        }

        public Task<(bool Success, string? ErrorMessage, object? Data)> ChangePasswordAsync(string currentPwd, string newPwd, CancellationToken ct = default)
            => _apiClient.Auth.ChangePasswordAsync(new ChangePasswordRequest
            {
                CurrentPassword = currentPwd,
                NewPassword = newPwd
            }, ct);

        public Task<(bool Success, string? ErrorMessage, byte[]? Content, string? FileName)> ExportCsvReportAsync(string section, int days, CancellationToken ct = default)
            => _apiClient.Reports.DownloadCsvAsync(section, days, ct);

        public Task<(bool Success, string? ErrorMessage, byte[]? Content, string? FileName)> ExportHtmlReportAsync(int days, CancellationToken ct = default)
            => _apiClient.Reports.DownloadHtmlReportAsync(days, ct);

        public Task<(bool Success, string? ErrorMessage, ReminderRunResultDto? Data)> RunMaintenanceRemindersAsync(CancellationToken ct = default)
            => _apiClient.Reports.RunMaintenanceRemindersAsync(ct);
    }
}
