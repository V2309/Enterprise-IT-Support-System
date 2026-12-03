using DeskPilot.Shared.DTO;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        public ObservableCollection<ChatConversationDto> ChatConversations { get; set; } = new();
        public ObservableCollection<ChatMessageDto> CurrentChatMessages { get; set; } = new();

        private ChatConversationDto? _selectedConversation;
        public ChatConversationDto? SelectedConversation
        {
            get => _selectedConversation;
            set
            {
                if (_selectedConversation != value)
                {
                    _selectedConversation = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(HasSelectedConversation));
                    if (value != null)
                    {
                        value.UnreadCount = 0;
                        _ = LoadChatHistoryAsync(value.MachineName);
                    }
                }
            }
        }

        public bool HasSelectedConversation => SelectedConversation != null;

        public async Task LoadChatConversationsAsync()
        {
            if (_hubService.IsConnected)
            {
                try
                {
                    var convs = await _hubService.GetChatConversationsAsync();
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        ChatConversations.Clear();
                        foreach (var c in convs)
                        {
                            ChatConversations.Add(c);
                        }

                        if (SelectedConversation == null && ChatConversations.Count > 0)
                        {
                            SelectedConversation = ChatConversations[0];
                        }
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Chat Error] Tải danh sách hội thoại: {ex.Message}");
                }
            }
        }

        public async Task LoadChatHistoryAsync(string machineName)
        {
            if (_hubService.IsConnected)
            {
                try
                {
                    var history = await _hubService.GetChatHistoryAsync(machineName, 50);
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        CurrentChatMessages.Clear();
                        foreach (var m in history)
                        {
                            CurrentChatMessages.Add(m);
                        }
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[Chat Error] Tải lịch sử chat {machineName}: {ex.Message}");
                }
            }
        }

        public async Task<string?> UploadChatImageStreamAsync(System.IO.Stream stream, string fileName)
        {
            var (success, error, url) = await _apiClient.UploadChatImageStreamAsync(stream, fileName);
            if (!success || string.IsNullOrEmpty(url))
            {
                await DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowErrorAsync(
                    "Lỗi Tải Ảnh",
                    $"Không thể tải ảnh lên ImageKit: {error ?? "Không xác định"}");
                return null;
            }
            return url;
        }

        public async Task<string?> UploadChatImageAsync(string filePath)
        {
            var (success, error, url) = await _apiClient.UploadChatImageAsync(filePath);
            if (!success || string.IsNullOrEmpty(url))
            {
                await DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowErrorAsync(
                    "Lỗi Tải Ảnh",
                    $"Không thể tải ảnh lên ImageKit: {error ?? "Không xác định"}");
                return null;
            }
            return url;
        }

        public async Task SendChatMessageAsync(string message, string? imageUrl = null)
        {
            if (SelectedConversation == null) return;

            message = message.Trim();
            imageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();

            if (string.IsNullOrEmpty(message) && string.IsNullOrEmpty(imageUrl)) return;

            if (_hubService.IsConnected)
            {
                try
                {
                    await _hubService.ReplyChatMessageAsync(SelectedConversation.MachineName, message, imageUrl);
                }
                catch (Exception ex)
                {
                    _ = DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowErrorAsync(
                        "Lỗi Gửi Tin Nhắn",
                        $"Không thể gửi tin nhắn tới {SelectedConversation.MachineName}: {ex.Message}");
                }
            }
            else
            {
                _ = DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowWarningAsync(
                    "Mất Kết Nối",
                    "Chưa kết nối được với Server. Vui lòng thử lại sau.");
            }
        }
    }
}
