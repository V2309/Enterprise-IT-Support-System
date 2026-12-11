using System;
using System.Collections.Generic;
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
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services.Background
{
    public sealed record SlaScanSummary(int WarningsSent, int EscalationsTriggered);

    /// <summary>
    /// Dịch vụ nền quét SLA mỗi 60 giây:
    /// - Cảnh báo trước hạn SLA (15–30 phút tùy Priority)
    /// - Tự động leo thang lên SuperAdmin khi quá hạn SLA chưa hoàn tất (hoặc chưa ai nhận)
    /// </summary>
    public class SlaMonitorService : BackgroundService
    {
        private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(20);
        private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(60);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHubContext<SupportHub> _hubContext;
        private readonly ILogger<SlaMonitorService> _logger;

        public SlaMonitorService(
            IServiceScopeFactory scopeFactory,
            IHubContext<SupportHub> hubContext,
            ILogger<SlaMonitorService> logger)
        {
            _scopeFactory = scopeFactory;
            _hubContext = hubContext;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try { await Task.Delay(InitialDelay, stoppingToken); }
            catch (OperationCanceledException) { return; }

            using var timer = new PeriodicTimer(ScanInterval);
            try
            {
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    try
                    {
                        var summary = await RunScanOnceAsync(stoppingToken);
                        if (summary.WarningsSent > 0 || summary.EscalationsTriggered > 0)
                        {
                            _logger.LogInformation(
                                "[SlaMonitor] Cảnh báo sắp quá hạn: {Warnings}, Leo thang quá hạn: {Escalations}",
                                summary.WarningsSent, summary.EscalationsTriggered);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "[SlaMonitor] Lỗi khi quét SLA.");
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }

        public async Task<SlaScanSummary> RunScanOnceAsync(CancellationToken ct = default)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var slaAlertService = scope.ServiceProvider.GetRequiredService<ISlaAlertService>();
            var notificationDispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();

            var now = DateTime.UtcNow;
            var policies = await slaAlertService.GetSlaPolicyMapAsync(ct);

            var openTickets = await db.Tickets
                .Where(t => t.Status != TicketStatus.Resolved && t.SlaDueAt != null)
                .ToListAsync(ct);

            if (openTickets.Count == 0)
                return new SlaScanSummary(0, 0);

            int warningsSent = 0;
            int escalationsTriggered = 0;

            foreach (var ticket in openTickets)
            {
                var policy = policies.GetValueOrDefault(ticket.Priority) ?? new SlaPolicy
                {
                    Priority = ticket.Priority,
                    TargetMinutes = 480,
                    WarningBeforeMinutes = 30,
                    AutoEscalate = true
                };

                var dueUtc = DateTime.SpecifyKind(ticket.SlaDueAt!.Value, DateTimeKind.Utc);
                var warnAtUtc = dueUtc.AddMinutes(-Math.Max(1, policy.WarningBeforeMinutes));

                // 1. Quá hạn SLA -> Leo thang lên SuperAdmin (chỉ chạy 1 lần mỗi ticket)
                if (now > dueUtc && !ticket.IsEscalated)
                {
                    var lead = policy.AutoEscalate
                        ? await SelectEscalationLeadAsync(db, ticket.AssignedToUserId, ct)
                        : null;

                    ticket.IsEscalated = true;
                    ticket.EscalatedAt = now;
                    ticket.SlaWarningSentAt ??= now;

                    if (lead != null)
                    {
                        var leadName = string.IsNullOrWhiteSpace(lead.FullName) ? lead.Username : lead.FullName;
                        ticket.EscalatedToUserId = lead.Id;
                        ticket.EscalatedToName = leadName;

                        // Nếu chưa ai nhận hoặc chưa có phản hồi đầu tiên -> tự gán cho trưởng nhóm
                        if (!ticket.AssignedToUserId.HasValue)
                        {
                            ticket.AssignedToUserId = lead.Id;
                            ticket.AssignedToName = leadName;
                        }
                    }

                    await db.SaveChangesAsync(ct);

                    var overdueMins = Math.Max(1, (int)(now - dueUtc).TotalMinutes);
                    var title = $"[QUÁ HẠN SLA] Ticket #{ticket.Id} ({ticket.MachineName}) trễ {overdueMins} phút";
                    var body =
                        $"Ticket #{ticket.Id} - Máy: {ticket.MachineName} ({ticket.UserName})\n" +
                        $"Mức ưu tiên: {TicketPriorityLevels.GetDisplayName(ticket.Priority.ToString())} · Nhóm: {TicketCategories.GetDisplayName(ticket.Category.ToString())}\n" +
                        $"Nội dung: {ticket.Description}\n" +
                        $"Phụ trách hiện tại: {ticket.AssignedToName ?? "Chưa có ai nhận"}\n" +
                        (ticket.EscalatedToName != null ? $"Đã tự động leo thang lên Trưởng nhóm (SuperAdmin): {ticket.EscalatedToName}." : "Cần xử lý ngay lập tức.");

                    var extraEmails = new List<string>();
                    if (!string.IsNullOrWhiteSpace(lead?.Email)) extraEmails.Add(lead.Email);

                    var mailResult = await notificationDispatcher.DispatchAsync(new OutboundNotificationMessage(
                        EventType: NotificationEventTypes.SlaBreach,
                        Severity: TicketPriorityLevels.Critical,
                        Title: title,
                        BodyText: body,
                        MachineName: ticket.MachineName,
                        TicketId: ticket.Id,
                        ExtraRecipients: extraEmails), ct);

                    var alertEvent = await slaAlertService.RecordAlertEventAsync(new AlertEvent
                    {
                        RuleName = "Giám sát SLA (Quá hạn)",
                        EventType = NotificationEventTypes.SlaBreach,
                        Severity = TicketPriorityLevels.Critical,
                        MachineName = ticket.MachineName,
                        Title = title,
                        Message = body,
                        ActionTaken = ticket.EscalatedToName != null ? $"Leo thang → {ticket.EscalatedToName}" : "Đánh dấu vi phạm SLA",
                        RelatedTicketId = ticket.Id,
                        EmailSent = mailResult.Sent,
                        EmailError = mailResult.ErrorMessage
                    }, ct);

                    var dto = TicketService.ToDto(ticket);
                    await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveTicketUpdated", dto, ct);
                    await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveAlertEvent", alertEvent, ct);

                    escalationsTriggered++;
                }
                // 2. Sắp vi phạm SLA (trong khoảng 15–30 phút trước hạn) -> Cảnh báo 1 lần
                else if (now >= warnAtUtc && now <= dueUtc && ticket.SlaWarningSentAt == null)
                {
                    ticket.SlaWarningSentAt = now;
                    await db.SaveChangesAsync(ct);

                    var remainMins = Math.Max(1, (int)Math.Ceiling((dueUtc - now).TotalMinutes));
                    var title = $"[SẮP QUÁ HẠN SLA] Ticket #{ticket.Id} ({ticket.MachineName}) còn {remainMins} phút";
                    var body =
                        $"Ticket #{ticket.Id} - Máy: {ticket.MachineName} ({ticket.UserName})\n" +
                        $"Mức ưu tiên: {TicketPriorityLevels.GetDisplayName(ticket.Priority.ToString())} · Nhóm: {TicketCategories.GetDisplayName(ticket.Category.ToString())}\n" +
                        $"Nội dung: {ticket.Description}\n" +
                        $"Phụ trách: {ticket.AssignedToName ?? "Chưa phân công"}\n" +
                        $"Hạn SLA: {dueUtc.ToLocalTime():dd/MM/yyyy HH:mm} (còn khoảng {remainMins} phút).";

                    var extraEmails = new List<string>();
                    if (ticket.AssignedToUserId.HasValue)
                    {
                        var assigneeEmail = await db.Users.AsNoTracking()
                            .Where(u => u.Id == ticket.AssignedToUserId.Value)
                            .Select(u => u.Email)
                            .FirstOrDefaultAsync(ct);
                        if (!string.IsNullOrWhiteSpace(assigneeEmail)) extraEmails.Add(assigneeEmail);
                    }

                    var mailResult = await notificationDispatcher.DispatchAsync(new OutboundNotificationMessage(
                        EventType: NotificationEventTypes.SlaWarning,
                        Severity: TicketPriorityLevels.High,
                        Title: title,
                        BodyText: body,
                        MachineName: ticket.MachineName,
                        TicketId: ticket.Id,
                        ExtraRecipients: extraEmails), ct);

                    var alertEvent = await slaAlertService.RecordAlertEventAsync(new AlertEvent
                    {
                        RuleName = "Giám sát SLA (Cảnh báo sớm)",
                        EventType = NotificationEventTypes.SlaWarning,
                        Severity = TicketPriorityLevels.High,
                        MachineName = ticket.MachineName,
                        Title = title,
                        Message = body,
                        ActionTaken = $"Cảnh báo trước {remainMins} phút",
                        RelatedTicketId = ticket.Id,
                        EmailSent = mailResult.Sent,
                        EmailError = mailResult.ErrorMessage
                    }, ct);

                    var dto = TicketService.ToDto(ticket);
                    await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveTicketUpdated", dto, ct);
                    await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveAlertEvent", alertEvent, ct);

                    warningsSent++;
                }
            }

            return new SlaScanSummary(warningsSent, escalationsTriggered);
        }

        private static async Task<User?> SelectEscalationLeadAsync(AppDbContext db, Guid? currentAssigneeId, CancellationToken ct)
        {
            var superAdmins = await db.Users
                .AsNoTracking()
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .Where(u => u.IsActive && u.UserRoles.Any(ur => ur.Role.Name == Permissions.SystemRoles.SuperAdmin))
                .ToListAsync(ct);

            if (superAdmins.Count == 0) return null;

            // Nếu có SuperAdmin khác với người đang giữ ticket thì ưu tiên chọn người đó
            var preferred = currentAssigneeId.HasValue
                ? superAdmins.Where(u => u.Id != currentAssigneeId.Value).ToList()
                : superAdmins;
            var pool = preferred.Count > 0 ? preferred : superAdmins;

            var loads = await db.Tickets
                .AsNoTracking()
                .Where(t => t.Status != TicketStatus.Resolved && t.AssignedToUserId.HasValue)
                .GroupBy(t => t.AssignedToUserId!.Value)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

            return pool
                .OrderBy(u => loads.GetValueOrDefault(u.Id, 0))
                .ThenBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
    }
}
