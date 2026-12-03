using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Agent
{
    public record ClientAiReply(
        string ReplyText,
        string? SuggestedCommand = null,
        bool EscalatedToTicket = false);

    public interface IAiAgentService
    {
        bool IsConfigured { get; }

        /// <summary>
        /// Feature #48: AI L1 Support Agent xử lý tin nhắn/ảnh từ nhân viên máy trạm.
        /// </summary>
        Task<ClientAiReply?> ProcessClientChatAsync(
            string machineName,
            string userName,
            string message,
            string? imageUrl,
            List<ChatMessageDto> recentHistory,
            CancellationToken ct = default);

        /// <summary>
        /// Feature #49: Admin AI Command Bar xử lý truy vấn/ra lệnh bằng ngôn ngữ tự nhiên.
        /// </summary>
        Task<AdminAiQueryResponse> ProcessAdminCommandAsync(
            string prompt,
            string operatorName,
            CancellationToken ct = default);

        /// <summary>
        /// Thực thi một hành động đã được IT Admin xác nhận từ AI Command Bar.
        /// </summary>
        Task<AdminAiExecuteActionResult> ExecutePendingActionAsync(
            AdminAiPendingAction action,
            string operatorName,
            CancellationToken ct = default);
    }
}
