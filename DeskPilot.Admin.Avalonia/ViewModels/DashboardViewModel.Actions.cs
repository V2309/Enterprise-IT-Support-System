using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        public ObservableCollection<ActionLogDto> ActionLogs { get; set; } = new();

        public event Action<string, string, bool, string>? OnCommandFeedback;
        public event Action<RemoteScreenshotResponseDto>? OnScreenshotResultReceived;

        private void RaiseCommandFeedback(string machineName, string commandName, bool isSuccess, string message)
            => OnCommandFeedback?.Invoke(machineName, commandName, isSuccess, message);

        private void RaiseScreenshotResult(RemoteScreenshotResponseDto response)
            => OnScreenshotResultReceived?.Invoke(response);

        // Yêu cầu chụp màn hình từ xa có xin phép tới máy trạm
        public async Task<bool> RequestRemoteScreenshotAsync(string targetMachine, string? reason = null)
        {
            if (!_hubService.IsConnected)
            {
                _ = DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowWarningAsync(
                    "Thông Báo Kết Nối",
                    "Chưa kết nối được với Server! Đang tự động kết nối lại...");
                _ = _hubService.ConnectWithRetryAsync();
                return false;
            }

            try
            {
                await _hubService.RequestRemoteScreenshotAsync(targetMachine, reason);
                AddIncident(targetMachine, "", "Đã gửi yêu cầu chụp màn hình (chờ nhân viên đồng ý)", "Xin phép", "#2563eb", "#eff6ff", "#1d4ed8");
                return true;
            }
            catch (Exception ex)
            {
                _ = DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowWarningAsync(
                    "Không Thể Yêu Cầu Chụp Màn Hình",
                    CleanHubError(ex));
                return false;
            }
        }

        // Phát lệnh từ xa xuống máy chỉ định
        public async Task SendCommandAsync(string targetMachine, string commandName)
        {
            if (_hubService.IsConnected)
            {
                try
                {
                    await _hubService.SendCommandToClientAsync(targetMachine, commandName);
                    AddIncident(targetMachine, "", $"Đã gửi lệnh: {RemoteCommands.GetDisplayName(commandName)}", "Đang chạy", "#3b82f6", "#eff6ff", "#2563eb");
                }
                catch (Exception ex)
                {
                    _ = DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowWarningAsync(
                        "Không Thể Gửi Lệnh",
                        CleanHubError(ex));
                }
            }
            else
            {
                _ = DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowWarningAsync(
                    "Thông Báo Kết Nối",
                    "Chưa kết nối được với Server! Đang tự động kết nối lại...");
                _ = _hubService.ConnectWithRetryAsync();
            }
        }

        // Tải lịch sử 20 lệnh can thiệp gần nhất từ PostgreSQL
        public async Task LoadActionLogsAsync()
        {
            if (_hubService.IsConnected)
            {
                try
                {
                    var logs = await _hubService.GetRecentActionLogsAsync();
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        ActionLogs.Clear();
                        foreach (var log in logs)
                        {
                            ActionLogs.Add(log);
                        }
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Lỗi tải ActionLogs: {ex.Message}");
                }
            }
        }

        private static string CleanHubError(Exception ex)
        {
            const string marker = "HubException: ";
            var idx = ex.Message.IndexOf(marker, StringComparison.Ordinal);
            return idx >= 0 ? ex.Message[(idx + marker.Length)..] : ex.Message;
        }
    }
}
