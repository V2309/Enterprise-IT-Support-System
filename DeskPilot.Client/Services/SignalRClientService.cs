using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR.Client;
using DeskPilot.Client.Helpers;
using DeskPilot.Client.Models;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Client.Services
{
    public class SignalRClientService
    {
        private HubConnection? _hubConnection;
        private readonly string _serverUrl;
        private readonly string _apiKey;
        private readonly RunbookExecutor _runbookExecutor;
        private readonly SemaphoreSlim _connectLock = new(1, 1);
        private int _retryLoopRunning;

        // Sự kiện thông báo trạng thái kết nối
        public event Action<string>? OnStatusChanged;

        // Sự kiện báo cho UI sau khi đã thực thi xong một lệnh từ Admin (tên lệnh, kết quả)
        public event Action<string, CommandResult>? OnRemoteCommandExecuted;

        // Sự kiện khi nhận được tin nhắn chat (từ IT hoặc do chính mình gửi được broadcast lại)
        public event Action<ChatMessageDto>? OnChatMessageReceived;

        // Sự kiện khi Ticket của máy này vừa được đóng -> hiện đánh giá CSAT 1–5 sao
        public event Action<TicketClosedNotificationDto>? OnTicketClosedForRating;

        // Sự kiện khi IT Admin gửi yêu cầu chụp màn hình có xin phép
        public event Action<RemoteScreenshotRequestDto>? OnScreenshotConsentRequested;

        public SignalRClientService(ClientSettings settings, RunbookExecutor runbookExecutor)
        {
            _runbookExecutor = runbookExecutor;
            _serverUrl = settings.HubUrl;
            _apiKey = settings.ApiKey;

            if (string.IsNullOrWhiteSpace(_apiKey))
            {
                Debug.WriteLine("[SignalR Client] Thiếu ServerSettings:ApiKey - Server sẽ từ chối kết nối.");
            }
        }

        public Task StartConnectionAsync()
        {
            _hubConnection = new HubConnectionBuilder()
                .WithUrl(_serverUrl, options =>
                {
                    options.Headers[HubHeaders.ApiKey] = _apiKey;
                    options.Headers[HubHeaders.MachineName] = Environment.MachineName;
                })
                .WithAutomaticReconnect(new[] { TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10) })
                .Build();

            // Lắng nghe lệnh từ IT Admin gửi xuống (Server chỉ gửi vào nhóm riêng của máy này)
            _hubConnection.On<string, string>("ExecuteCommand", async (targetMachine, commandName) =>
            {
                // Kiểm tra thêm một lớp phòng trường hợp gửi nhầm
                if (!targetMachine.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) return;

                var result = await _runbookExecutor.ExecuteAsync(commandName);

                OnRemoteCommandExecuted?.Invoke(commandName, result);

                // Gửi báo cáo kết quả thực thi ngược về Server
                try
                {
                    await _hubConnection.InvokeAsync("ReportCommandResult", Environment.MachineName, commandName, result.IsSuccess, result.Message);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SignalR Client] Không gửi được kết quả lệnh: {ex.Message}");
                }
            });

            // Lắng nghe tin nhắn chat từ IT Admin (hoặc tin nhắn chính mình gửi được xác nhận)
            _hubConnection.On<ChatMessageDto>("ReceiveChatMessage", (chatMsg) =>
            {
                OnChatMessageReceived?.Invoke(chatMsg);
            });

            // Lắng nghe thông báo Ticket vừa đóng để hiện đánh giá hài lòng (CSAT)
            _hubConnection.On<TicketClosedNotificationDto>("TicketClosedForRating", (notice) =>
            {
                OnTicketClosedForRating?.Invoke(notice);
            });

            // Lắng nghe yêu cầu chụp màn hình từ xa có xin phép từ IT Admin
            _hubConnection.On<RemoteScreenshotRequestDto>("RequestScreenshotConsent", (req) =>
            {
                OnScreenshotConsentRequested?.Invoke(req);
            });

            _hubConnection.Reconnecting += error =>
            {
                OnStatusChanged?.Invoke("Mất kết nối, đang thử lại...");
                return Task.CompletedTask;
            };

            _hubConnection.Reconnected += connectionId =>
            {
                OnStatusChanged?.Invoke("Đã kết nối lại Server");
                return Task.CompletedTask;
            };

            // Chỉ kích hoạt khi auto-reconnect đã bỏ cuộc => chuyển sang vòng lặp thử lại vô hạn
            _hubConnection.Closed += error =>
            {
                OnStatusChanged?.Invoke("Ngắt kết nối Server, đang kết nối lại...");
                _ = ConnectWithRetryAsync();
                return Task.CompletedTask;
            };

            // Bắt đầu kết nối với vòng lặp thử lại chạy ngầm (không chặn UI)
            _ = ConnectWithRetryAsync();
            return Task.CompletedTask;
        }

        // Vòng lặp tự động kết nối lại cho đến khi Server sẵn sàng (chỉ 1 vòng lặp chạy tại một thời điểm)
        private async Task ConnectWithRetryAsync()
        {
            if (Interlocked.Exchange(ref _retryLoopRunning, 1) == 1) return;

            try
            {
                while (_hubConnection != null && _hubConnection.State != HubConnectionState.Connected)
                {
                    OnStatusChanged?.Invoke("Đang kết nối Server...");
                    if (await TryStartAsync())
                    {
                        OnStatusChanged?.Invoke(AppConstants.ConnectedStatusText);
                        break;
                    }

                    OnStatusChanged?.Invoke("Chờ Server khởi động, thử lại sau 2s...");
                    await Task.Delay(2000);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _retryLoopRunning, 0);
            }
        }

        // StartAsync được bảo vệ bởi lock để tránh gọi đồng thời (HubConnection sẽ ném lỗi nếu Start 2 lần)
        private async Task<bool> TryStartAsync()
        {
            if (_hubConnection == null) return false;

            await _connectLock.WaitAsync();
            try
            {
                if (_hubConnection.State == HubConnectionState.Connected) return true;
                if (_hubConnection.State != HubConnectionState.Disconnected) return false;

                await _hubConnection.StartAsync();
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SignalR Client] Kết nối thất bại: {ex.Message}");
                return false;
            }
            finally
            {
                _connectLock.Release();
            }
        }

        // Gửi yêu cầu hỗ trợ lên Server (có tự động kết nối lại nếu chưa kịp kết nối)
        public async Task SendTicketAsync(string description)
        {
            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                await TryStartAsync();
            }

            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                throw new InvalidOperationException("Chưa kết nối được tới Server SignalR! Vui lòng kiểm tra Server đang chạy.");
            }

            try
            {
                await _hubConnection.InvokeAsync("CreateTicket",
                    Environment.MachineName,
                    Environment.UserName,
                    description);
            }
            catch (Exception ex)
            {
                throw new Exception($"Lỗi gửi lên Server: {ex.Message}", ex);
            }
        }

        public async Task SendHeartbeatAsync(MachineStatusDto status)
        {
            if (_hubConnection?.State != HubConnectionState.Connected) return;

            try
            {
                // SendAsync: fire-and-forget, không cần chờ Server trả kết quả => nhẹ hơn InvokeAsync
                await _hubConnection.SendAsync("SendHeartbeat", status);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SignalR Client] Gửi heartbeat thất bại: {ex.Message}");
            }
        }

        // Gửi tin nhắn chat từ nhân viên lên IT Support (hỗ trợ kèm ảnh ImageKit)
        public async Task<ChatMessageDto?> SendChatMessageAsync(string message, string? imageUrl = null)
        {
            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                await TryStartAsync();
            }

            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                throw new InvalidOperationException("Chưa kết nối được tới Server! Vui lòng thử lại sau.");
            }

            try
            {
                return await _hubConnection.InvokeAsync<ChatMessageDto>(
                    "SendChatMessage",
                    Environment.UserName,
                    message,
                    imageUrl);
            }
            catch (Exception ex)
            {
                throw new Exception($"Không thể gửi tin nhắn: {ex.Message}", ex);
            }
        }

        // Tải lịch sử chat của máy trạm này
        public async Task<List<ChatMessageDto>> GetChatHistoryAsync()
        {
            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                await TryStartAsync();
            }

            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                return new List<ChatMessageDto>();
            }

            try
            {
                return await _hubConnection.InvokeAsync<List<ChatMessageDto>>("GetMyChatHistory", 50);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SignalR Client] Không tải được lịch sử chat: {ex.Message}");
                return new List<ChatMessageDto>();
            }
        }

        // Báo cáo kết quả tự sửa lỗi theo gợi ý của AI Agent về Server
        public async Task ReportCommandResultAsync(string commandName, bool isSuccess, string message)
        {
            if (_hubConnection?.State != HubConnectionState.Connected) return;
            try
            {
                await _hubConnection.InvokeAsync("ReportCommandResult", Environment.MachineName, commandName, isSuccess, message);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SignalR Client] Không gửi được kết quả lệnh: {ex.Message}");
            }
        }

        // Gửi đánh giá hài lòng CSAT (1–5 sao) cho Ticket đã đóng
        public async Task<TicketDto?> SubmitTicketRatingAsync(int ticketId, int rating, string? comment, string target)
        {
            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                await TryStartAsync();
            }

            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                throw new InvalidOperationException("Chưa kết nối được tới Server!");
            }

            return await _hubConnection.InvokeAsync<TicketDto>("SubmitTicketRating", ticketId, rating, comment, target);
        }

        // Báo kết quả chụp màn hình từ xa (đồng ý kèm URL ảnh hoặc từ chối) lên Server
        public async Task ReportScreenshotResultAsync(RemoteScreenshotResponseDto response)
        {
            if (_hubConnection is null || _hubConnection.State != HubConnectionState.Connected)
            {
                await TryStartAsync();
            }

            if (_hubConnection?.State != HubConnectionState.Connected) return;

            try
            {
                await _hubConnection.InvokeAsync("ReportScreenshotResult", response);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SignalR Client] Không gửi được kết quả chụp màn hình: {ex.Message}");
            }
        }
    }
}