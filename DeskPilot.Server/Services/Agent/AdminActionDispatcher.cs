using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Hubs;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DeskPilot.Server.Services.Agent
{
    /// <summary>
    /// Shared dispatcher for admin actions (remote commands, ticket resolution, maintenance creation)
    /// used by both AdminCopilotAgent and SupportHub.
    /// </summary>
    public class AdminActionDispatcher
    {
        private static readonly ConcurrentDictionary<string, (DateTime ExpiresAtUtc, AdminAiExecuteActionResult Result)> IdempotencyCache = new();
        private static readonly TimeSpan IdempotencyTtl = TimeSpan.FromMinutes(10);

        private readonly MachineStateCache _machineCache;
        private readonly IActionLogService _actionLogService;
        private readonly ITicketService _ticketService;
        private readonly IMaintenanceService _maintenanceService;
        private readonly IHubContext<SupportHub> _hubContext;
        private readonly ILogger<AdminActionDispatcher> _logger;
        private readonly IAiPersistenceService? _persistence;

        public AdminActionDispatcher(
            MachineStateCache machineCache,
            IActionLogService actionLogService,
            ITicketService ticketService,
            IMaintenanceService maintenanceService,
            IHubContext<SupportHub> hubContext,
            ILogger<AdminActionDispatcher>? logger = null,
            IAiPersistenceService? persistence = null)
        {
            _machineCache = machineCache;
            _actionLogService = actionLogService;
            _ticketService = ticketService;
            _maintenanceService = maintenanceService;
            _hubContext = hubContext;
            _logger = logger ?? NullLogger<AdminActionDispatcher>.Instance;
            _persistence = persistence;
        }

        public async Task SendCommandOrThrowAsync(
            string targetMachineName,
            string commandName,
            string operatorName,
            CancellationToken ct = default,
            Guid? operatorUserId = null)
        {
            var command = RemoteCommands.Normalize(commandName)
                ?? throw new HubException($"Lệnh không hợp lệ: {commandName}");

            if (string.IsNullOrWhiteSpace(targetMachineName) || !_machineCache.IsOnline(targetMachineName))
            {
                throw new HubException($"Máy {targetMachineName} đang offline, không thể gửi lệnh.");
            }

            await DispatchCommandToMachineAsync(targetMachineName, command, operatorName, operatorUserId, ct);
        }

        public async Task<ActionLogDto?> ResolveTicketAsync(
            int ticketId,
            string operatorName,
            CancellationToken ct = default,
            Guid? operatorUserId = null)
        {
            var ticketInfo = await _ticketService.GetByIdAsync(ticketId, ct);
            var log = await _ticketService.ResolveAsync(ticketId, operatorName, operatorUserId, ct);
            if (log == null) return null;

            await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("TicketResolved", ticketId, ct);
            await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveNewActionLog", log, ct);

            // Gửi thông báo đóng phiếu xuống máy trạm để hiện hộp thoại đánh giá CSAT 1–5 sao
            var targetMachine = ticketInfo?.MachineName ?? log.TargetMachine;
            if (!string.IsNullOrWhiteSpace(targetMachine))
            {
                var closedNotice = new TicketClosedNotificationDto
                {
                    TicketId = ticketId,
                    MachineName = targetMachine,
                    Description = ticketInfo?.Description ?? log.CommandName,
                    ResolvedByName = operatorName,
                    ResolvedAtUtc = DateTime.UtcNow
                };
                await _hubContext.Clients.Group(SupportHub.MachineGroup(targetMachine))
                    .SendAsync("TicketClosedForRating", closedNotice, ct);
            }

            return log;
        }

        public async Task<AdminAiExecuteActionResult> ExecutePendingActionAsync(
            AdminAiPendingAction action,
            string operatorName,
            CancellationToken ct = default,
            Guid? operatorUserId = null)
        {
            var key = string.IsNullOrWhiteSpace(action.IdempotencyKey) ? null : action.IdempotencyKey.Trim();
            if (key != null)
            {
                AdminAiExecuteActionResult? cachedResult = null;
                if (_persistence != null)
                {
                    cachedResult = await _persistence.TryGetIdempotencyResultAsync(key, ct);
                }
                else if (IdempotencyCache.TryGetValue(key, out var memCached) && memCached.ExpiresAtUtc > DateTime.UtcNow)
                {
                    cachedResult = memCached.Result;
                }

                if (cachedResult != null)
                {
                    _logger.LogInformation(
                        "[AgentTrace] event=approval_idempotency_hit key={Key} action={ActionType} operator={Operator}",
                        key, action.ActionType, operatorName);
                    return cachedResult;
                }
            }

            var result = await ExecutePendingActionCoreAsync(action, operatorName, operatorUserId, ct);

            if (key != null && result.IsSuccess)
            {
                if (_persistence != null)
                {
                    await _persistence.SaveIdempotencyResultAsync(key, action.ActionType, result, IdempotencyTtl, ct);
                }
                else
                {
                    CleanupExpiredIdempotencyEntries();
                    IdempotencyCache[key] = (DateTime.UtcNow.Add(IdempotencyTtl), result);
                }
            }

            _logger.LogInformation(
                "[AgentTrace] event=approval_executed key={Key} action={ActionType} operator={Operator} success={Success}",
                key ?? "none", action.ActionType, operatorName, result.IsSuccess);

            return result;
        }

        private static void CleanupExpiredIdempotencyEntries()
        {
            if (IdempotencyCache.Count <= 200) return;
            var now = DateTime.UtcNow;
            foreach (var kvp in IdempotencyCache)
            {
                if (kvp.Value.ExpiresAtUtc <= now)
                {
                    IdempotencyCache.TryRemove(kvp.Key, out _);
                }
            }
        }

        private async Task<AdminAiExecuteActionResult> ExecutePendingActionCoreAsync(
            AdminAiPendingAction action,
            string operatorName,
            Guid? operatorUserId,
            CancellationToken ct)
        {
            if (action.ActionType == "ExecuteCommand")
            {
                var cmd = RemoteCommands.Normalize(action.CommandName);
                if (cmd == null)
                    return new AdminAiExecuteActionResult { IsSuccess = false, Message = "Lệnh không hợp lệ." };

                var targets = action.TargetMachines.Count > 0
                    ? action.TargetMachines
                    : (!string.IsNullOrWhiteSpace(action.TargetMachine) ? new List<string> { action.TargetMachine } : new List<string>());

                int sentCount = 0;
                var offline = new List<string>();
                foreach (var machine in targets)
                {
                    if (!_machineCache.IsOnline(machine))
                    {
                        offline.Add(machine);
                        continue;
                    }

                    await DispatchCommandToMachineAsync(machine, cmd, operatorName, operatorUserId, ct);
                    sentCount++;
                }

                var msg = $"Đã gửi lệnh {cmd} tới {sentCount} máy.";
                if (offline.Count > 0) msg += $" (Bỏ qua máy offline: {string.Join(", ", offline)})";
                return new AdminAiExecuteActionResult { IsSuccess = sentCount > 0, Message = msg };
            }

            if (action.ActionType == "ResolveTicket" && action.TicketId.HasValue)
            {
                var log = await ResolveTicketAsync(action.TicketId.Value, operatorName, ct, operatorUserId);
                if (log == null)
                    return new AdminAiExecuteActionResult { IsSuccess = false, Message = $"Không tìm thấy Ticket #{action.TicketId.Value}." };

                return new AdminAiExecuteActionResult { IsSuccess = true, Message = $"Đã hoàn tất Ticket #{action.TicketId.Value}." };
            }

            if (action.ActionType == "CreateMaintenance")
            {
                var created = await _maintenanceService.CreateAsync(new MaintenanceScheduleUpsertRequest
                {
                    Title = action.MaintenanceTitle ?? "Bảo trì định kỳ",
                    Department = action.Department,
                    MaintenanceType = action.MaintenanceType ?? "FullInspection",
                    Frequency = "OneTime",
                    ScheduledDate = DateTime.UtcNow.AddDays(Math.Max(0, action.ScheduledDaysFromNow)),
                    AssignedTechnician = action.AssignedTo ?? operatorName,
                    Status = "Planned"
                }, ct);

                return new AdminAiExecuteActionResult
                {
                    IsSuccess = true,
                    Message = $"Đã tạo lịch bảo trì \"{created.Title}\" (ngày {created.DueDateFormatted})."
                };
            }

            return new AdminAiExecuteActionResult { IsSuccess = false, Message = "Loại hành động không được hỗ trợ." };
        }

        private async Task DispatchCommandToMachineAsync(
            string machineName,
            string normalizedCommand,
            string operatorName,
            Guid? operatorUserId,
            CancellationToken ct)
        {
            var log = await _actionLogService.CreateAsync(machineName, normalizedCommand, operatorName, operatorUserId, ct);
            await _hubContext.Clients.Group(SupportHub.MachineGroup(machineName)).SendAsync("ExecuteCommand", machineName, normalizedCommand, ct);
            await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveNewActionLog", log, ct);

            // Ghi nhận FirstResponseAt khi IT Admin gửi lệnh can thiệp xuống máy (bỏ qua Auto-Remediation tự động)
            if (!string.Equals(operatorName, "Auto-Remediation", StringComparison.OrdinalIgnoreCase))
            {
                var updatedTickets = await _ticketService.RecordFirstResponseByMachineAsync(machineName, ct);
                foreach (var updated in updatedTickets)
                {
                    await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveTicketUpdated", updated, ct);
                }
            }
        }
    }
}
