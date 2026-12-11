using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Hubs;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.SignalR;

namespace DeskPilot.Server.Services.Chat
{
    /// <summary>
    /// Shared chat validation, persistence, and dual-group SignalR broadcast for SupportHub and AiChatOrchestrator.
    /// </summary>
    public class ChatDispatchService
    {
        public const int MaxMessageLength = 2000;

        private readonly IChatService _chatService;
        private readonly IHubContext<SupportHub> _hubContext;
        private readonly ITicketService? _ticketService;

        public ChatDispatchService(
            IChatService chatService,
            IHubContext<SupportHub> hubContext,
            ITicketService? ticketService = null)
        {
            _chatService = chatService;
            _hubContext = hubContext;
            _ticketService = ticketService;
        }

        public async Task<ChatMessageDto> SendAndBroadcastAsync(
            string machineName,
            string senderName,
            string? message,
            string? imageUrl,
            bool isFromAdmin,
            bool isFromAi = false,
            string? suggestedCommand = null,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(machineName))
                throw new HubException("Chưa chọn máy trạm để trả lời.");

            var normalizedMessage = (message ?? string.Empty).Trim();
            var normalizedImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();

            if (string.IsNullOrEmpty(normalizedMessage) && string.IsNullOrEmpty(normalizedImageUrl))
                throw new HubException("Nội dung tin nhắn hoặc hình ảnh không được để trống.");

            if (string.IsNullOrEmpty(normalizedMessage) && !string.IsNullOrEmpty(normalizedImageUrl))
                normalizedMessage = "[Hình ảnh]";

            if (normalizedMessage.Length > MaxMessageLength)
                normalizedMessage = normalizedMessage[..MaxMessageLength];

            var normalizedSender = string.IsNullOrWhiteSpace(senderName)
                ? (isFromAdmin ? "IT Admin" : "Nhân viên")
                : senderName.Trim();

            var chatDto = await _chatService.SaveMessageAsync(
                machineName,
                normalizedSender,
                normalizedMessage,
                isFromAdmin,
                normalizedImageUrl,
                isFromAi,
                suggestedCommand);

            await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveChatMessage", chatDto, ct);
            await _hubContext.Clients.Group(SupportHub.MachineGroup(machineName)).SendAsync("ReceiveChatMessage", chatDto, ct);

            // Ghi nhận FirstResponseAt tự động khi IT Admin (người thật) trả lời chat cho máy đang có ticket mở
            if (isFromAdmin && !isFromAi && _ticketService != null)
            {
                var updatedTickets = await _ticketService.RecordFirstResponseByMachineAsync(machineName, ct);
                foreach (var updated in updatedTickets)
                {
                    await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveTicketUpdated", updated, ct);
                }
            }

            return chatDto;
        }
    }
}
