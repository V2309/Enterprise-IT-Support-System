using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Notifications
{
    public sealed record OutboundNotificationMessage(
        string EventType,
        string Severity,
        string Title,
        string BodyText,
        string? MachineName = null,
        int? TicketId = null,
        IReadOnlyCollection<string>? ExtraRecipients = null);

    public sealed record NotificationDispatchResult(
        bool Sent,
        string? ErrorMessage = null);

    /// <summary>
    /// Giao diện mở rộng cho từng loại kênh thông báo (Email hiện tại; Telegram/Teams/Webhook về sau).
    /// </summary>
    public interface INotificationChannelSender
    {
        string ChannelType { get; }
        Task<NotificationDispatchResult> SendAsync(OutboundNotificationMessage message, CancellationToken ct = default);
    }

    public interface INotificationDispatcher
    {
        Task<NotificationDispatchResult> DispatchAsync(OutboundNotificationMessage message, CancellationToken ct = default);
        Task<NotificationDispatchResult> SendDirectEmailAsync(string toEmail, string subject, string bodyText, string severity = "Medium", CancellationToken ct = default);
        Task<EmailNotificationConfigDto> GetEmailConfigAsync(CancellationToken ct = default);
        Task<EmailNotificationConfigDto> SaveEmailConfigAsync(EmailNotificationConfigDto request, CancellationToken ct = default);
        Task<TestEmailResultDto> SendTestEmailAsync(string? targetEmail = null, CancellationToken ct = default);
        Task<bool> ShouldNotifyBorrowerOnLoanDueAsync(CancellationToken ct = default);
    }
}
