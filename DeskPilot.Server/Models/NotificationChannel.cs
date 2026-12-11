using System;

namespace DeskPilot.Server.Models
{
    /// <summary>
    /// Kênh gửi cảnh báo ra ngoài (Email SMTP hiện tại, mở rộng cho Telegram/Teams/Webhook về sau).
    /// </summary>
    public class NotificationChannel
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string ChannelType { get; set; } = "Email";
        public string Name { get; set; } = "Email SMTP";
        public bool IsEnabled { get; set; }
        public string ConfigJson { get; set; } = "{}";
        public string SubscribedEventsJson { get; set; } = "[]";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
