using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Notifications
{
    /// <summary>
    /// Điều phối thông báo Outbound qua các kênh đã đăng ký (hiện tại là Email SMTP, sẵn sàng mở rộng Telegram/Teams/Webhook).
    /// </summary>
    public class NotificationDispatcher : INotificationDispatcher
    {
        private readonly IEnumerable<INotificationChannelSender> _senders;
        private readonly SmtpEmailNotificationSender _emailSender;

        public NotificationDispatcher(
            IEnumerable<INotificationChannelSender> senders,
            SmtpEmailNotificationSender emailSender)
        {
            _senders = senders;
            _emailSender = emailSender;
        }

        public async Task<NotificationDispatchResult> DispatchAsync(OutboundNotificationMessage message, CancellationToken ct = default)
        {
            bool anySent = false;
            string? lastError = null;

            foreach (var sender in _senders)
            {
                var res = await sender.SendAsync(message, ct);
                if (res.Sent) anySent = true;
                else if (!string.IsNullOrWhiteSpace(res.ErrorMessage)) lastError = res.ErrorMessage;
            }

            return new NotificationDispatchResult(anySent, anySent ? null : lastError);
        }

        public Task<NotificationDispatchResult> SendDirectEmailAsync(string toEmail, string subject, string bodyText, string severity = "Medium", CancellationToken ct = default) =>
            _emailSender.SendDirectEmailAsync(toEmail, subject, bodyText, severity, ct);

        public Task<EmailNotificationConfigDto> GetEmailConfigAsync(CancellationToken ct = default) =>
            _emailSender.GetConfigDtoAsync(ct);

        public Task<EmailNotificationConfigDto> SaveEmailConfigAsync(EmailNotificationConfigDto request, CancellationToken ct = default) =>
            _emailSender.SaveConfigAsync(request, ct);

        public Task<TestEmailResultDto> SendTestEmailAsync(string? targetEmail = null, CancellationToken ct = default) =>
            _emailSender.SendTestEmailAsync(targetEmail, ct);

        public Task<bool> ShouldNotifyBorrowerOnLoanDueAsync(CancellationToken ct = default) =>
            _emailSender.ShouldNotifyBorrowerOnLoanDueAsync(ct);
    }
}
