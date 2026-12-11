using System;
using System.Media;
using DeskPilot.Client.Models;
using DeskPilot.Shared.DTO;
using Hardcodet.Wpf.TaskbarNotification;

namespace DeskPilot.Client.Services
{
    public sealed class TrayIconService : IDisposable
    {
        private readonly TaskbarIcon _notifyIcon;

        public TrayIconService(TaskbarIcon notifyIcon)
        {
            _notifyIcon = notifyIcon;
        }

        public void ShowRemoteCommandResult(CommandResult result)
        {
            _notifyIcon.ShowBalloonTip(
                "IT Support vừa chạy lệnh khắc phục",
                result.Message,
                result.IsSuccess ? BalloonIcon.Info : BalloonIcon.Warning);
        }

        public void ShowIncomingChatNotification(ChatMessageDto msg)
        {
            try
            {
                SystemSounds.Asterisk.Play();
            }
            catch
            {
                // Ignore audio playback errors on headless/muted systems
            }

            var notifyText = !string.IsNullOrWhiteSpace(msg.Message) && msg.Message != "[Hình ảnh]"
                ? msg.Message
                : "Đã gửi cho bạn một hình ảnh.";

            _notifyIcon.ShowBalloonTip(
                $"IT Support ({msg.SenderName})",
                notifyText,
                BalloonIcon.Info);
        }

        public void ShowInfoNotification(string title, string message, bool isWarning = false)
        {
            _notifyIcon.ShowBalloonTip(
                title,
                message,
                isWarning ? BalloonIcon.Warning : BalloonIcon.Info);
        }

        public void Dispose()
        {
            _notifyIcon.Dispose();
        }
    }
}
