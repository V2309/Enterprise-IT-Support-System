using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Hubs;
using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Server.Services.AlertsSla;
using DeskPilot.Server.Services.Notifications;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services.Background
{
    public enum AlertEvaluationOutcome
    {
        None = 0,
        TriggerRule = 1,
        TriggerRemediationFallback = 2
    }

    /// <summary>
    /// Bộ theo dõi ngưỡng kéo dài (sustained threshold) + cooldown + hậu kiểm tự phục hồi theo từng cặp (Rule, Machine).
    /// Tách riêng để dễ unit-test chính xác theo thời gian giả lập.
    /// </summary>
    public class SustainedAlertTracker
    {
        private sealed class RuleMachineState
        {
            public DateTime? BreachStartedAtUtc { get; set; }
            public DateTime? LastTriggeredAtUtc { get; set; }
            public DateTime? LastRemediationAtUtc { get; set; }
            public bool FallbackTicketCreated { get; set; }
        }

        private readonly ConcurrentDictionary<string, RuleMachineState> _states = new(StringComparer.OrdinalIgnoreCase);

        public static bool IsConditionBreached(AlertRule rule, MachineStatusDto machine)
        {
            if (rule.MetricType == AlertMetricType.MachineOffline)
                return !machine.IsOnline;

            if (!machine.IsOnline)
                return false;

            return rule.MetricType switch
            {
                AlertMetricType.CpuPercent => machine.CpuUsagePercent > rule.ThresholdValue,
                AlertMetricType.RamPercent => machine.RamUsagePercent > rule.ThresholdValue,
                AlertMetricType.DiskPercent => machine.DiskUsagePercent > rule.ThresholdValue,
                AlertMetricType.SpoolerStopped => !string.Equals(machine.SpoolerStatus, "Running", StringComparison.OrdinalIgnoreCase),
                _ => false
            };
        }

        public AlertEvaluationOutcome Evaluate(AlertRule rule, MachineStatusDto machine, DateTime nowUtc)
        {
            var key = $"{rule.Id:N}:{machine.MachineName}";
            var state = _states.GetOrAdd(key, _ => new RuleMachineState());

            bool breached = IsConditionBreached(rule, machine);
            if (!breached)
            {
                // Máy đã phục hồi: reset trạng thái vi phạm hiện tại, giữ LastTriggeredAtUtc để chống flap
                state.BreachStartedAtUtc = null;
                state.LastRemediationAtUtc = null;
                state.FallbackTicketCreated = false;
                return AlertEvaluationOutcome.None;
            }

            state.BreachStartedAtUtc ??= nowUtc;
            var breachDurationSec = (nowUtc - state.BreachStartedAtUtc.Value).TotalSeconds;
            if (breachDurationSec < Math.Max(1, rule.DurationSeconds))
                return AlertEvaluationOutcome.None;

            // Nếu đã chạy Auto-Remediation trước đó mà ngưỡng vẫn tiếp tục vi phạm sau 2 phút -> tạo Ticket dự phòng
            if (state.LastRemediationAtUtc.HasValue && !state.FallbackTicketCreated)
            {
                var verifyWaitSec = Math.Clamp(rule.DurationSeconds / 2, 60, 180);
                if ((nowUtc - state.LastRemediationAtUtc.Value).TotalSeconds >= verifyWaitSec)
                {
                    state.FallbackTicketCreated = true;
                    return AlertEvaluationOutcome.TriggerRemediationFallback;
                }
            }

            var cooldownMin = Math.Max(1, rule.CooldownMinutes);
            if (state.LastTriggeredAtUtc.HasValue && (nowUtc - state.LastTriggeredAtUtc.Value).TotalMinutes < cooldownMin)
                return AlertEvaluationOutcome.None;

            state.LastTriggeredAtUtc = nowUtc;
            return AlertEvaluationOutcome.TriggerRule;
        }

        public void MarkRemediationDispatched(Guid ruleId, string machineName, DateTime nowUtc)
        {
            var key = $"{ruleId:N}:{machineName}";
            var state = _states.GetOrAdd(key, _ => new RuleMachineState());
            state.LastRemediationAtUtc = nowUtc;
            state.FallbackTicketCreated = false;
        }
    }

    /// <summary>
    /// Dịch vụ nền giám sát các Alert Rules theo ngưỡng kéo dài (CPU/RAM/Disk/Print Spooler/Offline),
    /// kích hoạt Auto-Remediation an toàn (whitelist + cooldown) và tự tạo Ticket / gửi Email cảnh báo.
    /// </summary>
    public class ProactiveAlertMonitorService : BackgroundService
    {
        private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(10);

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly MachineStateCache _machineCache;
        private readonly IHubContext<SupportHub> _hubContext;
        private readonly ILogger<ProactiveAlertMonitorService> _logger;
        private readonly SustainedAlertTracker _tracker = new();

        public ProactiveAlertMonitorService(
            IServiceScopeFactory scopeFactory,
            MachineStateCache machineCache,
            IHubContext<SupportHub> hubContext,
            ILogger<ProactiveAlertMonitorService> logger)
        {
            _scopeFactory = scopeFactory;
            _machineCache = machineCache;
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
                        await ScanOnceAsync(stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "[ProactiveAlertMonitor] Lỗi khi quét Alert Rules.");
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        }

        public async Task ScanOnceAsync(CancellationToken ct = default)
        {
            var machines = _machineCache.GetAll();
            if (machines.Count == 0) return;

            using var scope = _scopeFactory.CreateScope();
            var slaAlertService = scope.ServiceProvider.GetRequiredService<ISlaAlertService>();
            var rules = await slaAlertService.GetEnabledAlertRuleEntitiesAsync(ct);
            if (rules.Count == 0) return;

            var nowUtc = DateTime.UtcNow;

            foreach (var rule in rules)
            {
                foreach (var machine in machines)
                {
                    if (rule.CriticalMachinesOnly && !machine.IsCritical)
                        continue;

                    var outcome = _tracker.Evaluate(rule, machine, nowUtc);
                    if (outcome == AlertEvaluationOutcome.None) continue;

                    if (outcome == AlertEvaluationOutcome.TriggerRule)
                    {
                        await HandleRuleTriggeredAsync(scope.ServiceProvider, rule, machine, nowUtc, ct);
                    }
                    else if (outcome == AlertEvaluationOutcome.TriggerRemediationFallback)
                    {
                        await HandleRemediationFallbackAsync(scope.ServiceProvider, rule, machine, ct);
                    }
                }
            }
        }

        private async Task HandleRuleTriggeredAsync(
            IServiceProvider sp,
            AlertRule rule,
            MachineStatusDto machine,
            DateTime nowUtc,
            CancellationToken ct)
        {
            var db = sp.GetRequiredService<AppDbContext>();
            var ticketService = sp.GetRequiredService<ITicketService>();
            var dispatcher = sp.GetRequiredService<AdminActionDispatcher>();
            var slaAlertService = sp.GetRequiredService<ISlaAlertService>();
            var notificationDispatcher = sp.GetRequiredService<INotificationDispatcher>();

            var metricDetail = FormatMetricValue(rule, machine);
            var actions = new List<string>();
            int? ticketId = null;
            bool remediationFailed = false;
            bool remediationRan = false;

            // 1. Auto-Remediation an toàn (chỉ cho phép lệnh trong whitelist & máy đang Online)
            if (!string.IsNullOrWhiteSpace(rule.AutoRemediateCommand)
                && SlaAlertService.SafeAutoRemediateCommands.Contains(rule.AutoRemediateCommand)
                && machine.IsOnline)
            {
                try
                {
                    await dispatcher.SendCommandOrThrowAsync(
                        machine.MachineName,
                        rule.AutoRemediateCommand,
                        "Auto-Remediation",
                        ct);

                    _tracker.MarkRemediationDispatched(rule.Id, machine.MachineName, nowUtc);
                    remediationRan = true;
                    actions.Add($"Tự chạy {RemoteCommands.GetDisplayName(rule.AutoRemediateCommand)}");
                    _logger.LogInformation(
                        "[Auto-Remediation] Rule '{Rule}' đã tự gửi lệnh {Cmd} xuống máy {Machine} ({Metric})",
                        rule.Name, rule.AutoRemediateCommand, machine.MachineName, metricDetail);
                }
                catch (Exception ex)
                {
                    remediationFailed = true;
                    actions.Add($"Auto-Remediation lỗi: {ex.Message}");
                    _logger.LogWarning(ex, "[Auto-Remediation] Lỗi khi gửi lệnh {Cmd} tới {Machine}", rule.AutoRemediateCommand, machine.MachineName);
                }
            }

            // 2. Tạo Ticket tự động (nếu rule yêu cầu hoặc Auto-Remediation thất bại)
            if (rule.CreateTicketOnTrigger || remediationFailed)
            {
                var marker = $"[AlertRule:{rule.Id.ToString("N")[..6].ToUpperInvariant()}:{machine.MachineName}]";
                var duplicate = await db.Tickets.AsNoTracking()
                    .AnyAsync(t => t.Status != TicketStatus.Resolved && t.Description.Contains(marker), ct);

                if (!duplicate)
                {
                    var desc = $"{marker} {rule.Name} trên máy {machine.MachineName} ({metricDetail}, kéo dài ≥ {rule.DurationSeconds}s).";
                    var ticket = await ticketService.CreateAsync(
                        machine.MachineName,
                        "Giám sát tự động",
                        desc,
                        rule.Priority,
                        rule.Category,
                        triageSourceOverride: "AlertRule",
                        autoAssign: true,
                        ct: ct);

                    ticketId = ticket.Id;
                    actions.Add($"Tạo Ticket #{ticket.Id}");

                    await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                        .SendAsync("ReceiveNewTicket", ticket, ct);
                }
                else
                {
                    actions.Add("Đã có Ticket mở");
                }
            }

            // 3. Gửi Email cảnh báo Outbound (nếu rule bật SendEmailOnTrigger)
            var title = $"{rule.Name} — {machine.MachineName}";
            var body =
                $"Máy trạm: {machine.MachineName} (User: {machine.UserName})\n" +
                $"Quy tắc kích hoạt: {rule.Name}\n" +
                $"Thông số ghi nhận: {metricDetail} (duy trì ≥ {rule.DurationSeconds} giây)\n" +
                $"Hành động hệ thống: {(actions.Count > 0 ? string.Join(" · ", actions) : "Ghi nhận cảnh báo")}";

            NotificationDispatchResult mailRes = new(false, null);
            if (rule.SendEmailOnTrigger)
            {
                var eventType = remediationRan && !rule.CreateTicketOnTrigger
                    ? NotificationEventTypes.AutoRemediation
                    : NotificationEventTypes.CriticalAlert;

                mailRes = await notificationDispatcher.DispatchAsync(new OutboundNotificationMessage(
                    EventType: eventType,
                    Severity: rule.Priority.ToString(),
                    Title: title,
                    BodyText: body,
                    MachineName: machine.MachineName,
                    TicketId: ticketId), ct);
            }

            var alertEvent = await slaAlertService.RecordAlertEventAsync(new AlertEvent
            {
                RuleId = rule.Id,
                RuleName = rule.Name,
                EventType = remediationRan ? NotificationEventTypes.AutoRemediation : NotificationEventTypes.CriticalAlert,
                Severity = rule.Priority.ToString(),
                MachineName = machine.MachineName,
                Title = title,
                Message = body,
                ActionTaken = actions.Count > 0 ? string.Join(" · ", actions) : "Chỉ ghi nhận",
                RelatedTicketId = ticketId,
                EmailSent = mailRes.Sent,
                EmailError = mailRes.ErrorMessage
            }, ct);

            await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                .SendAsync("ReceiveAlertEvent", alertEvent, ct);
        }

        private async Task HandleRemediationFallbackAsync(
            IServiceProvider sp,
            AlertRule rule,
            MachineStatusDto machine,
            CancellationToken ct)
        {
            var db = sp.GetRequiredService<AppDbContext>();
            var ticketService = sp.GetRequiredService<ITicketService>();
            var slaAlertService = sp.GetRequiredService<ISlaAlertService>();
            var notificationDispatcher = sp.GetRequiredService<INotificationDispatcher>();

            var metricDetail = FormatMetricValue(rule, machine);
            var marker = $"[AutoFixFallback:{rule.Id.ToString("N")[..6].ToUpperInvariant()}:{machine.MachineName}]";
            var duplicate = await db.Tickets.AsNoTracking()
                .AnyAsync(t => t.Status != TicketStatus.Resolved && t.Description.Contains(marker), ct);

            int? ticketId = null;
            if (!duplicate)
            {
                var desc = $"{marker} Auto-Remediation ({rule.AutoRemediateCommand}) đã chạy nhưng {rule.Name} vẫn tiếp diễn trên {machine.MachineName} ({metricDetail}). Cần IT kiểm tra thủ công.";
                var ticket = await ticketService.CreateAsync(
                    machine.MachineName,
                    "Giám sát tự động",
                    desc,
                    rule.Priority,
                    rule.Category,
                    triageSourceOverride: "AlertRule",
                    autoAssign: true,
                    ct: ct);

                ticketId = ticket.Id;
                await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                    .SendAsync("ReceiveNewTicket", ticket, ct);
            }

            var title = $"[Tự phục hồi chưa xử lý dứt điểm] {rule.Name} — {machine.MachineName}";
            var body =
                $"Hệ thống đã tự chạy lệnh {rule.AutoRemediateCommand} trên máy {machine.MachineName}, nhưng tình trạng vẫn tiếp diễn ({metricDetail}).\n" +
                (ticketId.HasValue ? $"Đã tự động mở Ticket #{ticketId.Value} để IT can thiệp trực tiếp." : "Đã có phiếu mở chờ IT can thiệp.");

            var mailRes = await notificationDispatcher.DispatchAsync(new OutboundNotificationMessage(
                EventType: NotificationEventTypes.CriticalAlert,
                Severity: TicketPriorityLevels.High,
                Title: title,
                BodyText: body,
                MachineName: machine.MachineName,
                TicketId: ticketId), ct);

            var alertEvent = await slaAlertService.RecordAlertEventAsync(new AlertEvent
            {
                RuleId = rule.Id,
                RuleName = rule.Name,
                EventType = NotificationEventTypes.CriticalAlert,
                Severity = TicketPriorityLevels.High,
                MachineName = machine.MachineName,
                Title = title,
                Message = body,
                ActionTaken = ticketId.HasValue ? $"Auto-Fix chưa hết → Tạo Ticket #{ticketId.Value}" : "Auto-Fix chưa hết (đã có Ticket)",
                RelatedTicketId = ticketId,
                EmailSent = mailRes.Sent,
                EmailError = mailRes.ErrorMessage
            }, ct);

            await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                .SendAsync("ReceiveAlertEvent", alertEvent, ct);
        }

        private static string FormatMetricValue(AlertRule rule, MachineStatusDto m) => rule.MetricType switch
        {
            AlertMetricType.CpuPercent => $"CPU {m.CpuUsagePercent:0.0}% (ngưỡng {rule.ThresholdValue:0}%)",
            AlertMetricType.RamPercent => $"RAM {m.RamUsagePercent:0.0}% (ngưỡng {rule.ThresholdValue:0}%)",
            AlertMetricType.DiskPercent => $"Ổ đĩa {m.DiskUsagePercent:0.0}% / còn {m.FreeDiskSpaceGB:0.1}GB (ngưỡng {rule.ThresholdValue:0}%)",
            AlertMetricType.SpoolerStopped => $"Print Spooler = {m.SpoolerStatus}",
            AlertMetricType.MachineOffline => "Mất kết nối (Offline)",
            _ => m.StatusMessage
        };
    }
}
