using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Shared.DTO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskPilot.Server.Services.Notifications
{
    /// <summary>
    /// Kênh gửi cảnh báo qua Email SMTP (hỗ trợ cấu hình từ PostgreSQL + fallback appsettings.local.json).
    /// </summary>
    public class SmtpEmailNotificationSender : INotificationChannelSender
    {
        public const string TypeName = "Email";
        public string ChannelType => TypeName;

        private readonly AppDbContext _db;
        private readonly EmailNotificationOptions _fallbackOptions;
        private readonly ILogger<SmtpEmailNotificationSender> _logger;

        public SmtpEmailNotificationSender(
            AppDbContext db,
            IOptions<EmailNotificationOptions> fallbackOptions,
            ILogger<SmtpEmailNotificationSender> logger)
        {
            _db = db;
            _fallbackOptions = fallbackOptions.Value;
            _logger = logger;
        }

        public async Task<NotificationDispatchResult> SendAsync(OutboundNotificationMessage message, CancellationToken ct = default)
        {
            var (isEnabled, cfg, subscribed, _) = await ResolveEffectiveConfigAsync(ct);
            if (!isEnabled)
                return new NotificationDispatchResult(false, null);

            if (subscribed.Count > 0 && !subscribed.Contains(message.EventType, StringComparer.OrdinalIgnoreCase))
                return new NotificationDispatchResult(false, null);

            var recipients = ParseEmails(cfg.Recipients);
            if (message.ExtraRecipients != null)
            {
                foreach (var extra in message.ExtraRecipients)
                {
                    if (IsValidEmail(extra) && !recipients.Contains(extra.Trim(), StringComparer.OrdinalIgnoreCase))
                        recipients.Add(extra.Trim());
                }
            }

            if (recipients.Count == 0)
                return new NotificationDispatchResult(false, "Chưa cấu hình địa chỉ Email người nhận IT.");

            var subject = $"[DeskPilot · {TicketPriorityLevels.GetDisplayName(message.Severity)}] {message.Title}";
            var html = BuildHtmlBody(message);
            return await SendRawEmailAsync(cfg, recipients, subject, html, ct);
        }

        public async Task<NotificationDispatchResult> SendDirectEmailAsync(
            string toEmail,
            string subject,
            string bodyText,
            string severity,
            CancellationToken ct = default)
        {
            if (!IsValidEmail(toEmail))
                return new NotificationDispatchResult(false, "Địa chỉ email không hợp lệ.");

            var (isEnabled, cfg, _, _) = await ResolveEffectiveConfigAsync(ct);
            if (!isEnabled)
                return new NotificationDispatchResult(false, null);

            var msg = new OutboundNotificationMessage(
                EventType: NotificationEventTypes.BorrowDueSoon,
                Severity: severity,
                Title: subject,
                BodyText: bodyText);

            var html = BuildHtmlBody(msg);
            return await SendRawEmailAsync(cfg, new[] { toEmail.Trim() }, subject, html, ct);
        }

        public async Task<EmailNotificationConfigDto> GetConfigDtoAsync(CancellationToken ct = default)
        {
            var (isEnabled, cfg, subscribed, usingFallback) = await ResolveEffectiveConfigAsync(ct);
            var channel = await _db.NotificationChannels.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ChannelType == TypeName, ct);

            return new EmailNotificationConfigDto
            {
                IsEnabled = isEnabled,
                SmtpHost = cfg.SmtpHost,
                SmtpPort = cfg.SmtpPort,
                EnableSsl = cfg.EnableSsl,
                Username = cfg.Username,
                Password = string.Empty,
                HasPassword = !string.IsNullOrWhiteSpace(cfg.Password),
                FromAddress = cfg.FromAddress,
                FromName = string.IsNullOrWhiteSpace(cfg.FromName) ? "DeskPilot IT Alerts" : cfg.FromName,
                Recipients = cfg.Recipients,
                NotifyBorrowerOnLoanDue = cfg.NotifyBorrowerOnLoanDue,
                UsingFallbackConfig = usingFallback,
                SubscribedEvents = subscribed,
                UpdatedAtUtc = channel?.UpdatedAt
            };
        }

        public async Task<EmailNotificationConfigDto> SaveConfigAsync(EmailNotificationConfigDto request, CancellationToken ct = default)
        {
            var channel = await _db.NotificationChannels
                .FirstOrDefaultAsync(c => c.ChannelType == TypeName, ct);

            StoredEmailChannelConfig existingCfg = new();
            if (channel != null && !string.IsNullOrWhiteSpace(channel.ConfigJson))
            {
                try
                {
                    existingCfg = JsonSerializer.Deserialize<StoredEmailChannelConfig>(channel.ConfigJson) ?? new();
                }
                catch { existingCfg = new(); }
            }

            var passwordToStore = !string.IsNullOrEmpty(request.Password)
                ? request.Password
                : (!string.IsNullOrEmpty(existingCfg.Password) ? existingCfg.Password : _fallbackOptions.Password);

            var newCfg = new StoredEmailChannelConfig
            {
                SmtpHost = (request.SmtpHost ?? string.Empty).Trim(),
                SmtpPort = request.SmtpPort is >= 1 and <= 65535 ? request.SmtpPort : 587,
                EnableSsl = request.EnableSsl,
                Username = (request.Username ?? string.Empty).Trim(),
                Password = passwordToStore ?? string.Empty,
                FromAddress = (request.FromAddress ?? string.Empty).Trim(),
                FromName = string.IsNullOrWhiteSpace(request.FromName) ? "DeskPilot IT Alerts" : request.FromName.Trim(),
                Recipients = (request.Recipients ?? string.Empty).Trim(),
                NotifyBorrowerOnLoanDue = request.NotifyBorrowerOnLoanDue
            };

            var sanitizedEvents = (request.SubscribedEvents ?? new List<string>())
                .Where(e => NotificationEventTypes.All.Contains(e, StringComparer.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (channel == null)
            {
                channel = new NotificationChannel
                {
                    Id = Guid.NewGuid(),
                    ChannelType = TypeName,
                    Name = "Email SMTP",
                    CreatedAt = DateTime.UtcNow
                };
                _db.NotificationChannels.Add(channel);
            }

            channel.IsEnabled = request.IsEnabled;
            channel.ConfigJson = JsonSerializer.Serialize(newCfg);
            channel.SubscribedEventsJson = JsonSerializer.Serialize(sanitizedEvents);
            channel.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);
            return await GetConfigDtoAsync(ct);
        }

        public async Task<TestEmailResultDto> SendTestEmailAsync(string? targetEmail, CancellationToken ct = default)
        {
            var (_, cfg, _, _) = await ResolveEffectiveConfigAsync(ct);
            if (string.IsNullOrWhiteSpace(cfg.SmtpHost))
                return new TestEmailResultDto { Success = false, Message = "Chưa cấu hình máy chủ SMTP Host." };

            var recipients = !string.IsNullOrWhiteSpace(targetEmail)
                ? ParseEmails(targetEmail)
                : ParseEmails(cfg.Recipients);

            if (recipients.Count == 0)
                return new TestEmailResultDto { Success = false, Message = "Vui lòng nhập ít nhất 1 địa chỉ Email nhận thử." };

            var testMsg = new OutboundNotificationMessage(
                EventType: NotificationEventTypes.CriticalAlert,
                Severity: TicketPriorityLevels.Medium,
                Title: "Kiểm tra kết nối Email Outbound DeskPilot",
                BodyText: $"Đây là email kiểm tra từ hệ thống DeskPilot lúc {DateTime.Now:dd/MM/yyyy HH:mm:ss}.\nNếu bạn nhận được email này, cấu hình SMTP đã hoạt động chính xác!");

            var res = await SendRawEmailAsync(cfg, recipients, "[DeskPilot] Email kiểm tra kết nối SMTP", BuildHtmlBody(testMsg), ct);
            return new TestEmailResultDto
            {
                Success = res.Sent,
                Message = res.Sent
                    ? $"Đã gửi email thử thành công tới {string.Join(", ", recipients)}."
                    : $"Gửi email thử thất bại: {res.ErrorMessage}"
            };
        }

        public async Task<bool> ShouldNotifyBorrowerOnLoanDueAsync(CancellationToken ct = default)
        {
            var (isEnabled, cfg, _, _) = await ResolveEffectiveConfigAsync(ct);
            return isEnabled && cfg.NotifyBorrowerOnLoanDue;
        }

        private async Task<(bool IsEnabled, StoredEmailChannelConfig Config, List<string> SubscribedEvents, bool UsingFallback)> ResolveEffectiveConfigAsync(CancellationToken ct)
        {
            var channel = await _db.NotificationChannels.AsNoTracking()
                .FirstOrDefaultAsync(c => c.ChannelType == TypeName, ct);

            StoredEmailChannelConfig? dbCfg = null;
            List<string>? dbEvents = null;

            if (channel != null && !string.IsNullOrWhiteSpace(channel.ConfigJson))
            {
                try { dbCfg = JsonSerializer.Deserialize<StoredEmailChannelConfig>(channel.ConfigJson); }
                catch { dbCfg = null; }
            }

            if (channel != null && !string.IsNullOrWhiteSpace(channel.SubscribedEventsJson))
            {
                try { dbEvents = JsonSerializer.Deserialize<List<string>>(channel.SubscribedEventsJson); }
                catch { dbEvents = null; }
            }

            bool hasDbHost = dbCfg != null && !string.IsNullOrWhiteSpace(dbCfg.SmtpHost);
            if (hasDbHost)
            {
                var merged = new StoredEmailChannelConfig
                {
                    SmtpHost = dbCfg!.SmtpHost,
                    SmtpPort = dbCfg.SmtpPort is >= 1 and <= 65535 ? dbCfg.SmtpPort : 587,
                    EnableSsl = dbCfg.EnableSsl,
                    Username = dbCfg.Username,
                    Password = !string.IsNullOrEmpty(dbCfg.Password) ? dbCfg.Password : _fallbackOptions.Password,
                    FromAddress = !string.IsNullOrWhiteSpace(dbCfg.FromAddress) ? dbCfg.FromAddress : dbCfg.Username,
                    FromName = string.IsNullOrWhiteSpace(dbCfg.FromName) ? "DeskPilot IT Alerts" : dbCfg.FromName,
                    Recipients = dbCfg.Recipients,
                    NotifyBorrowerOnLoanDue = dbCfg.NotifyBorrowerOnLoanDue
                };
                return (channel!.IsEnabled, merged, dbEvents ?? new List<string>(NotificationEventTypes.All), false);
            }

            // Fallback sang appsettings.local.json / biến môi trường nếu DB chưa nhập SMTP Host
            var fb = new StoredEmailChannelConfig
            {
                SmtpHost = _fallbackOptions.SmtpHost ?? string.Empty,
                SmtpPort = _fallbackOptions.SmtpPort is >= 1 and <= 65535 ? _fallbackOptions.SmtpPort : 587,
                EnableSsl = _fallbackOptions.EnableSsl,
                Username = _fallbackOptions.Username ?? string.Empty,
                Password = _fallbackOptions.Password ?? string.Empty,
                FromAddress = !string.IsNullOrWhiteSpace(_fallbackOptions.FromAddress) ? _fallbackOptions.FromAddress : (_fallbackOptions.Username ?? string.Empty),
                FromName = string.IsNullOrWhiteSpace(_fallbackOptions.FromName) ? "DeskPilot IT Alerts" : _fallbackOptions.FromName,
                Recipients = _fallbackOptions.Recipients ?? string.Empty,
                NotifyBorrowerOnLoanDue = _fallbackOptions.NotifyBorrowerOnLoanDue
            };

            bool fbEnabled = channel != null
                ? (channel.IsEnabled && !string.IsNullOrWhiteSpace(fb.SmtpHost))
                : (_fallbackOptions.IsEnabled && !string.IsNullOrWhiteSpace(fb.SmtpHost));

            var events = dbEvents is { Count: > 0 } ? dbEvents : (_fallbackOptions.SubscribedEvents ?? new List<string>(NotificationEventTypes.All));
            return (fbEnabled, fb, events, !string.IsNullOrWhiteSpace(fb.SmtpHost));
        }

        private async Task<NotificationDispatchResult> SendRawEmailAsync(
            StoredEmailChannelConfig cfg,
            IEnumerable<string> recipients,
            string subject,
            string htmlBody,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(cfg.SmtpHost))
                return new NotificationDispatchResult(false, "Thiếu SMTP Host.");

            var fromAddr = !string.IsNullOrWhiteSpace(cfg.FromAddress) ? cfg.FromAddress : cfg.Username;
            if (!IsValidEmail(fromAddr))
                return new NotificationDispatchResult(false, "Địa chỉ FromAddress / Username không hợp lệ.");

            try
            {
                using var mail = new MailMessage
                {
                    From = new MailAddress(fromAddr.Trim(), string.IsNullOrWhiteSpace(cfg.FromName) ? "DeskPilot IT Alerts" : cfg.FromName),
                    Subject = subject,
                    Body = htmlBody,
                    IsBodyHtml = true,
                    SubjectEncoding = Encoding.UTF8,
                    BodyEncoding = Encoding.UTF8
                };

                foreach (var r in recipients)
                {
                    if (IsValidEmail(r)) mail.To.Add(r.Trim());
                }

                if (mail.To.Count == 0)
                    return new NotificationDispatchResult(false, "Không có địa chỉ Email người nhận hợp lệ.");

                using var client = new SmtpClient(cfg.SmtpHost.Trim(), cfg.SmtpPort)
                {
                    EnableSsl = cfg.EnableSsl,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    Timeout = 15000
                };

                if (!string.IsNullOrWhiteSpace(cfg.Username))
                {
                    client.UseDefaultCredentials = false;
                    client.Credentials = new NetworkCredential(cfg.Username.Trim(), cfg.Password ?? string.Empty);
                }

                await client.SendMailAsync(mail, ct);
                _logger.LogInformation("[SMTP] Đã gửi Email '{Subject}' tới {Count} người nhận.", subject, mail.To.Count);
                return new NotificationDispatchResult(true, null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[SMTP] Gửi Email thất bại: {Subject}", subject);
                return new NotificationDispatchResult(false, ex.Message);
            }
        }

        private static string BuildHtmlBody(OutboundNotificationMessage message)
        {
            var accent = (message.Severity ?? "Medium").ToLowerInvariant() switch
            {
                "critical" => "#DC2626",
                "high" => "#EA580C",
                "low" => "#475569",
                _ => "#2563EB"
            };

            var encodedTitle = WebUtility.HtmlEncode(message.Title);
            var encodedBody = WebUtility.HtmlEncode(message.BodyText).Replace("\n", "<br/>");
            var severityLabel = WebUtility.HtmlEncode(TicketPriorityLevels.GetDisplayName(message.Severity));
            var metaRows = new StringBuilder();

            if (!string.IsNullOrWhiteSpace(message.MachineName))
                metaRows.Append($"<tr><td style='padding:4px 12px 4px 0;color:#64748b;'>Đối tượng / Máy:</td><td style='padding:4px 0;font-weight:600;color:#0f172a;'>{WebUtility.HtmlEncode(message.MachineName)}</td></tr>");
            if (message.TicketId.HasValue)
                metaRows.Append($"<tr><td style='padding:4px 12px 4px 0;color:#64748b;'>Phiếu Ticket:</td><td style='padding:4px 0;font-weight:600;color:#0f172a;'>#{message.TicketId.Value}</td></tr>");
            metaRows.Append($"<tr><td style='padding:4px 12px 4px 0;color:#64748b;'>Thời điểm:</td><td style='padding:4px 0;color:#0f172a;'>{DateTime.Now:dd/MM/yyyy HH:mm:ss}</td></tr>");

            return $@"<!DOCTYPE html>
<html>
<body style='margin:0;padding:24px;background:#f1f5f9;font-family:Segoe UI,Roboto,Arial,sans-serif;color:#0f172a;'>
  <div style='max-width:600px;margin:0 auto;background:#ffffff;border-radius:12px;border:1px solid #e2e8f0;overflow:hidden;'>
    <div style='background:{accent};color:#ffffff;padding:16px 24px;'>
      <div style='font-size:12px;text-transform:uppercase;letter-spacing:0.06em;opacity:0.9;'>DeskPilot IT Monitoring · Mức {severityLabel}</div>
      <div style='font-size:18px;font-weight:700;margin-top:4px;'>{encodedTitle}</div>
    </div>
    <div style='padding:20px 24px;'>
      <table style='border-collapse:collapse;font-size:13px;margin-bottom:16px;'>{metaRows}</table>
      <div style='background:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;padding:14px 16px;font-size:14px;line-height:1.6;color:#1e293b;'>
        {encodedBody}
      </div>
      <div style='margin-top:16px;font-size:12px;color:#94a3b8;'>Email tự động từ hệ thống quản trị IT DeskPilot.</div>
    </div>
  </div>
</body>
</html>";
        }

        private static List<string> ParseEmails(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return new List<string>();
            return raw.Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(e => e.Trim())
                .Where(IsValidEmail)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool IsValidEmail(string? email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            try
            {
                var addr = new MailAddress(email.Trim());
                return addr.Address.Contains('@');
            }
            catch
            {
                return false;
            }
        }
    }
}
