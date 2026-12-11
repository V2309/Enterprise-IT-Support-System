using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Hubs;
using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services.AlertsSla;
using DeskPilot.Server.Services.Notifications;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services
{
    public interface IMaintenanceReminderRunner
    {
        Task<ReminderRunResultDto> RunOnceAsync(CancellationToken ct = default);
    }

    /// <summary>
    /// Dịch vụ nền tự động quét lịch bảo trì sắp đến hạn/quá hạn (<= 7 ngày)
    /// và thiết bị sắp hết hạn bảo hành (<= 30 ngày) để tự động tạo Ticket nhắc việc.
    /// </summary>
    public class MaintenanceWarrantyReminderService : BackgroundService, IMaintenanceReminderRunner
    {
        private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHubContext<SupportHub> _hubContext;
        private readonly ILogger<MaintenanceWarrantyReminderService> _logger;

        public MaintenanceWarrantyReminderService(
            IServiceScopeFactory scopeFactory,
            IHubContext<SupportHub> hubContext,
            ILogger<MaintenanceWarrantyReminderService> logger)
        {
            _scopeFactory = scopeFactory;
            _hubContext = hubContext;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(InitialDelay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var result = await RunOnceAsync(stoppingToken);
                    if (result.MaintenanceTicketsCreated > 0 || result.WarrantyTicketsCreated > 0
                        || result.BorrowDueSoonTicketsCreated > 0 || result.BorrowOverdueTicketsCreated > 0)
                    {
                        _logger.LogInformation("[ReminderJob] {Summary}", result.Summary);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[ReminderJob] Lỗi khi quét nhắc lịch bảo trì / bảo hành.");
                }

                try
                {
                    await Task.Delay(CheckInterval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        public async Task<ReminderRunResultDto> RunOnceAsync(CancellationToken ct = default)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ticketService = scope.ServiceProvider.GetRequiredService<ITicketService>();
            var slaAlertService = scope.ServiceProvider.GetRequiredService<ISlaAlertService>();
            var notificationDispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();

            var today = DateTime.UtcNow.Date;
            var maintCutoff = today.AddDays(7);
            var warrantyMin = today.AddDays(-7);
            var warrantyMax = today.AddDays(30);

            var activeDescriptions = await db.Tickets.AsNoTracking()
                .Where(t => t.Status != TicketStatus.Resolved)
                .Select(t => t.Description)
                .ToListAsync(ct);

            var result = new ReminderRunResultDto { ExecutedAtUtc = DateTime.UtcNow };

            // 1. Quét lịch bảo trì sắp đến hạn trong 7 ngày hoặc quá hạn
            var dueSchedules = await db.MaintenanceSchedules.AsNoTracking()
                .Include(m => m.Device)
                .Where(m => m.Status != MaintenanceStatus.Completed
                         && m.Status != MaintenanceStatus.Cancelled
                         && m.ScheduledDate.Date <= maintCutoff)
                .ToListAsync(ct);

            foreach (var schedule in dueSchedules)
            {
                var shortId = schedule.Id.ToString("N")[..8].ToUpperInvariant();
                var marker = $"[Nhắc bảo trì #{shortId}]";
                if (activeDescriptions.Any(d => d.Contains(marker, StringComparison.OrdinalIgnoreCase)))
                {
                    result.SkippedDuplicates++;
                    continue;
                }

                var isOverdue = schedule.ScheduledDate.Date < today;
                var target = schedule.Device?.DeviceCode ?? schedule.Department ?? "Hệ thống IT";
                var statusNote = isOverdue ? "ĐÃ QUÁ HẠN" : "Sắp đến hạn";
                var desc = $"{marker} {statusNote}: {schedule.Title} (Hẹn ngày {schedule.ScheduledDate:dd/MM/yyyy} · Phụ trách: {schedule.AssignedTechnician})";

                var ticket = await ticketService.CreateAsync(
                    target,
                    "Hệ thống tự động",
                    desc,
                    isOverdue ? TicketPriority.High : TicketPriority.Low,
                    TicketCategory.Hardware,
                    triageSourceOverride: "Reminder",
                    autoAssign: true,
                    ct: ct);
                activeDescriptions.Add(desc);
                result.MaintenanceTicketsCreated++;

                await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                    .SendAsync("ReceiveNewTicket", ticket, cancellationToken: ct);
            }

            // 2. Quét thiết bị sắp hết hạn bảo hành trong 30 ngày tới
            var expiringDevices = await db.Devices.AsNoTracking()
                .Where(d => d.Status != DeviceStatus.Disposed
                         && d.WarrantyExpiry.HasValue
                         && d.WarrantyExpiry.Value.Date >= warrantyMin
                         && d.WarrantyExpiry.Value.Date <= warrantyMax)
                .ToListAsync(ct);

            foreach (var device in expiringDevices)
            {
                var marker = $"[Bảo hành {device.DeviceCode}]";
                if (activeDescriptions.Any(d => d.Contains(marker, StringComparison.OrdinalIgnoreCase)))
                {
                    result.SkippedDuplicates++;
                    continue;
                }

                var expDate = device.WarrantyExpiry!.Value.Date;
                var daysLeft = (expDate - today).Days;
                var note = daysLeft < 0
                    ? $"Đã hết hạn bảo hành {-daysLeft} ngày ({expDate:dd/MM/yyyy})"
                    : $"Còn {daysLeft} ngày hết hạn bảo hành ({expDate:dd/MM/yyyy})";
                var desc = $"{marker} Thiết bị {device.Name} ({device.Department ?? "Kho IT"}): {note}.";

                var ticket = await ticketService.CreateAsync(
                    device.DeviceCode,
                    "Hệ thống tự động",
                    desc,
                    daysLeft < 0 ? TicketPriority.High : TicketPriority.Low,
                    TicketCategory.Hardware,
                    triageSourceOverride: "Reminder",
                    autoAssign: true,
                    ct: ct);
                activeDescriptions.Add(desc);
                result.WarrantyTicketsCreated++;

                await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                    .SendAsync("ReceiveNewTicket", ticket, cancellationToken: ct);
            }

            // 3. Quét phiếu mượn thiết bị sắp đến hạn trả (trước 1 ngày) & đã quá hạn trả
            var tomorrow = today.AddDays(1);
            var activeBorrows = await db.DeviceBorrowRecords.AsNoTracking()
                .Include(b => b.Device)
                .Where(b => b.Status == BorrowStatus.Borrowing
                         && b.ExpectedReturnDate.HasValue
                         && b.ExpectedReturnDate.Value.Date <= tomorrow)
                .ToListAsync(ct);

            var notifyBorrower = await notificationDispatcher.ShouldNotifyBorrowerOnLoanDueAsync(ct);

            foreach (var borrow in activeBorrows)
            {
                var dueDate = borrow.ExpectedReturnDate!.Value.Date;
                var isOverdue = dueDate < today;
                var shortId = borrow.Id.ToString("N")[..8].ToUpperInvariant();
                var marker = isOverdue
                    ? $"[Quá hạn trả thiết bị #{shortId}]"
                    : $"[Nhắc trả thiết bị #{shortId}]";

                if (activeDescriptions.Any(d => d.Contains(marker, StringComparison.OrdinalIgnoreCase)))
                {
                    result.SkippedDuplicates++;
                    continue;
                }

                var deviceLabel = borrow.Device != null
                    ? $"{borrow.Device.Name} ({borrow.Device.DeviceCode})"
                    : $"Thiết bị #{borrow.DeviceId.ToString("N")[..6]}";
                var target = borrow.Device?.DeviceCode ?? borrow.MachineId ?? "Kho thiết bị";

                var daysDiff = (today - dueDate).Days;
                var statusLabel = isOverdue
                    ? $"ĐÃ QUÁ HẠN {daysDiff} ngày (hạn trả {dueDate:dd/MM/yyyy})"
                    : $"Sắp đến hạn trả vào ngày mai ({dueDate:dd/MM/yyyy})";

                var desc = $"{marker} {statusLabel} · Thiết bị: {deviceLabel} · Người mượn: {borrow.BorrowerName} ({borrow.BorrowerDepartment})" +
                           (!string.IsNullOrWhiteSpace(borrow.BorrowerPhone) ? $" · SĐT: {borrow.BorrowerPhone}" : "");

                var priority = isOverdue ? TicketPriority.High : TicketPriority.Low;
                var ticket = await ticketService.CreateAsync(
                    target,
                    "Hệ thống tự động",
                    desc,
                    priority,
                    TicketCategory.Software,
                    triageSourceOverride: "Reminder",
                    autoAssign: true,
                    ct: ct);

                activeDescriptions.Add(desc);
                if (isOverdue) result.BorrowOverdueTicketsCreated++;
                else result.BorrowDueSoonTicketsCreated++;

                await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                    .SendAsync("ReceiveNewTicket", ticket, cancellationToken: ct);

                // Gửi Email cảnh báo cho IT
                var eventType = isOverdue ? NotificationEventTypes.BorrowOverdue : NotificationEventTypes.BorrowDueSoon;
                var mailTitle = isOverdue
                    ? $"[QUÁ HẠN TRẢ THIẾT BỊ] {deviceLabel} — {borrow.BorrowerName}"
                    : $"[NHẮC HẠN TRẢ THIẾT BỊ] {deviceLabel} — {borrow.BorrowerName}";
                var mailBody =
                    $"Thiết bị: {deviceLabel}\n" +
                    $"Người mượn: {borrow.BorrowerName} ({borrow.BorrowerDepartment})\n" +
                    $"Email / SĐT: {borrow.BorrowerEmail ?? "—"} / {borrow.BorrowerPhone ?? "—"}\n" +
                    $"Tình trạng: {statusLabel}\n" +
                    $"Đã tạo Ticket #{ticket.Id} để theo dõi thu hồi thiết bị.";

                var itMailRes = await notificationDispatcher.DispatchAsync(new OutboundNotificationMessage(
                    EventType: eventType,
                    Severity: priority.ToString(),
                    Title: mailTitle,
                    BodyText: mailBody,
                    MachineName: target,
                    TicketId: ticket.Id), ct);

                // Gửi Email trực tiếp cho người mượn (nếu bật cấu hình & có BorrowerEmail)
                bool borrowerEmailed = false;
                if (notifyBorrower && !string.IsNullOrWhiteSpace(borrow.BorrowerEmail))
                {
                    var borrowerSubject = isOverdue
                        ? $"[DeskPilot] Nhắc trả thiết bị QUÁ HẠN: {deviceLabel}"
                        : $"[DeskPilot] Nhắc lịch trả thiết bị vào ngày mai: {deviceLabel}";
                    var borrowerBody =
                        $"Xin chào {borrow.BorrowerName},\n\n" +
                        $"Phiếu mượn thiết bị {deviceLabel} của bạn hiện {statusLabel}.\n" +
                        "Vui lòng sắp xếp bàn giao lại thiết bị cho bộ phận IT đúng hạn hoặc liên hệ IT nếu cần gia hạn.\n\n" +
                        "Trân trọng,\nBộ phận Hỗ trợ Kỹ thuật IT (DeskPilot)";

                    var bRes = await notificationDispatcher.SendDirectEmailAsync(
                        borrow.BorrowerEmail,
                        borrowerSubject,
                        borrowerBody,
                        priority.ToString(),
                        ct);
                    if (bRes.Sent)
                    {
                        borrowerEmailed = true;
                        result.BorrowerEmailsSent++;
                    }
                }

                var alertEvent = await slaAlertService.RecordAlertEventAsync(new AlertEvent
                {
                    RuleName = isOverdue ? "Nhắc phiếu mượn quá hạn" : "Nhắc phiếu mượn sắp đến hạn",
                    EventType = eventType,
                    Severity = priority.ToString(),
                    MachineName = target,
                    Title = mailTitle,
                    Message = mailBody,
                    ActionTaken = borrowerEmailed
                        ? $"Tạo Ticket #{ticket.Id} + Email người mượn ({borrow.BorrowerEmail})"
                        : $"Tạo Ticket #{ticket.Id}",
                    RelatedTicketId = ticket.Id,
                    EmailSent = itMailRes.Sent || borrowerEmailed,
                    EmailError = itMailRes.Sent ? null : itMailRes.ErrorMessage
                }, ct);

                await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                    .SendAsync("ReceiveAlertEvent", alertEvent, cancellationToken: ct);
            }

            return result;
        }
    }
}
