using System.Collections.Generic;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Notifications
{
    /// <summary>
    /// Cấu hình fallback từ appsettings.local.json / biến môi trường cho kênh Email SMTP.
    /// </summary>
    public class EmailNotificationOptions
    {
        public const string SectionName = "Notifications:Email";

        public bool IsEnabled { get; set; }
        public string SmtpHost { get; set; } = string.Empty;
        public int SmtpPort { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string FromAddress { get; set; } = string.Empty;
        public string FromName { get; set; } = "DeskPilot IT Alerts";
        public string Recipients { get; set; } = string.Empty;
        public bool NotifyBorrowerOnLoanDue { get; set; } = true;
        public List<string> SubscribedEvents { get; set; } = new(NotificationEventTypes.All);
    }

    /// <summary>
    /// Dữ liệu lưu trong cột notification_channels.config_json cho kênh Email.
    /// </summary>
    public class StoredEmailChannelConfig
    {
        public string SmtpHost { get; set; } = string.Empty;
        public int SmtpPort { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string FromAddress { get; set; } = string.Empty;
        public string FromName { get; set; } = "DeskPilot IT Alerts";
        public string Recipients { get; set; } = string.Empty;
        public bool NotifyBorrowerOnLoanDue { get; set; } = true;
    }
}
