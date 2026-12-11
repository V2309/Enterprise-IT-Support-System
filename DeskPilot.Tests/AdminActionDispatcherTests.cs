using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Hubs;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.SignalR;
using Xunit;

namespace DeskPilot.Tests;

public class AdminActionDispatcherTests
{
    private sealed class StubActionLogService : IActionLogService
    {
        public int CreateCount { get; private set; }

        public Task<ActionLogDto> CreateAsync(string targetMachine, string commandName, string executedBy = "IT Admin", Guid? executedByUserId = null, CancellationToken ct = default)
        {
            CreateCount++;
            return Task.FromResult(new ActionLogDto
            {
                Id = CreateCount,
                TargetMachine = targetMachine,
                CommandName = commandName,
                ExecutedBy = executedBy,
                ExecutedByUserId = executedByUserId
            });
        }

        public Task<List<ActionLogDto>> GetRecentAsync(int count = 20, CancellationToken ct = default)
            => Task.FromResult(new List<ActionLogDto>());
    }

    private sealed class StubTicketService : ITicketService
    {
        public int ResolveCount { get; private set; }

        public Task<TicketDto> CreateAsync(string machineName, string userName, string description, CancellationToken ct = default)
            => Task.FromResult(new TicketDto());

        public Task<TicketDto> CreateAsync(
            string machineName,
            string userName,
            string description,
            TicketPriority? priorityOverride,
            TicketCategory? categoryOverride,
            string? triageSourceOverride = null,
            bool autoAssign = true,
            CancellationToken ct = default)
            => Task.FromResult(new TicketDto());

        public Task<TicketDto?> UpdateTriageAsync(int ticketId, UpdateTicketTriageRequest request, CancellationToken ct = default)
            => Task.FromResult<TicketDto?>(new TicketDto { Id = ticketId });

        public Task<List<TicketDto>> RecordFirstResponseByMachineAsync(string machineName, CancellationToken ct = default)
            => Task.FromResult(new List<TicketDto>());

        public Task<List<TicketDto>> GetActiveAsync(CancellationToken ct = default)
            => Task.FromResult(new List<TicketDto>());

        public Task<TicketDto?> GetByIdAsync(int ticketId, CancellationToken ct = default)
            => Task.FromResult<TicketDto?>(new TicketDto { Id = ticketId, MachineName = "PC-01", Description = $"Ticket #{ticketId}" });

        public Task<TicketDto?> RateTicketAsync(int ticketId, string machineName, int rating, string? comment = null, string? target = "IT", CancellationToken ct = default)
            => Task.FromResult<TicketDto?>(new TicketDto { Id = ticketId, MachineName = machineName, SatisfactionRating = rating, SatisfactionComment = comment, SatisfactionTarget = target });

        public Task<CsatSummaryDto> GetCsatSummaryAsync(int days = 30, CancellationToken ct = default)
            => Task.FromResult(new CsatSummaryDto { PeriodDays = days });

        public Task<ActionLogDto?> ResolveAsync(int ticketId, string resolvedBy = "IT Admin", Guid? resolvedByUserId = null, CancellationToken ct = default)
        {
            ResolveCount++;
            return Task.FromResult<ActionLogDto?>(new ActionLogDto
            {
                Id = ticketId,
                TargetMachine = "PC-01",
                CommandName = $"ResolveTicket #{ticketId}",
                ExecutedBy = resolvedBy,
                ExecutedByUserId = resolvedByUserId
            });
        }

        public Task<TicketDto?> AssignAsync(int ticketId, Guid? assignedToUserId, CancellationToken ct = default)
            => Task.FromResult<TicketDto?>(new TicketDto { Id = ticketId, AssignedToUserId = assignedToUserId });

        public Task<bool> MarkAsReadAsync(int ticketId, CancellationToken ct = default)
            => Task.FromResult(true);

        public Task<int> MarkAllAsReadAsync(CancellationToken ct = default)
            => Task.FromResult(0);
    }

    private sealed class StubMaintenanceService : IMaintenanceService
    {
        public int CreateCount { get; private set; }

        public Task<List<MaintenanceScheduleDto>> GetAllAsync(string? status = null, string? department = null, Guid? deviceId = null, string? search = null, bool? isOverdue = null, CancellationToken ct = default)
            => Task.FromResult(new List<MaintenanceScheduleDto>());

        public Task<MaintenanceScheduleDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult<MaintenanceScheduleDto?>(null);

        public Task<MaintenanceScheduleDto> CreateAsync(MaintenanceScheduleUpsertRequest request, CancellationToken ct = default)
        {
            CreateCount++;
            return Task.FromResult(new MaintenanceScheduleDto
            {
                Id = Guid.NewGuid(),
                Title = request.Title,
                ScheduledDate = request.ScheduledDate
            });
        }

        public Task<MaintenanceScheduleDto?> UpdateAsync(Guid id, MaintenanceScheduleUpsertRequest request, CancellationToken ct = default)
            => Task.FromResult<MaintenanceScheduleDto?>(null);

        public Task<MaintenanceScheduleDto?> CompleteAsync(Guid id, CompleteMaintenanceRequest request, CancellationToken ct = default)
            => Task.FromResult<MaintenanceScheduleDto?>(null);

        public Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
            => Task.FromResult(false);
    }

    private sealed class NoOpClientProxy : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class NoOpHubClients : IHubClients
    {
        private readonly IClientProxy _proxy = new NoOpClientProxy();
        public IClientProxy All => _proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Client(string connectionId) => _proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => _proxy;
        public IClientProxy Group(string groupName) => _proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => _proxy;
        public IClientProxy User(string userId) => _proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => _proxy;
    }

    private sealed class NoOpHubContext : IHubContext<SupportHub>
    {
        public IHubClients Clients { get; } = new NoOpHubClients();
        public IGroupManager Groups => throw new NotImplementedException();
    }

    [Fact]
    public async Task ExecutePendingActionAsync_WithSameIdempotencyKey_ExecutesSideEffectOnlyOnce()
    {
        var ticketService = new StubTicketService();
        var dispatcher = new AdminActionDispatcher(
            new MachineStateCache(),
            new StubActionLogService(),
            ticketService,
            new StubMaintenanceService(),
            new NoOpHubContext());

        var action = new AdminAiPendingAction
        {
            ActionType = "ResolveTicket",
            TicketId = 42,
            IdempotencyKey = Guid.NewGuid().ToString("N")
        };

        var first = await dispatcher.ExecutePendingActionAsync(action, "admin-1");
        var second = await dispatcher.ExecutePendingActionAsync(action, "admin-1");

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Message, second.Message);
        Assert.Equal(1, ticketService.ResolveCount);
    }

    [Fact]
    public async Task ExecutePendingActionAsync_WithDifferentIdempotencyKeys_ExecutesTwice()
    {
        var maintenanceService = new StubMaintenanceService();
        var dispatcher = new AdminActionDispatcher(
            new MachineStateCache(),
            new StubActionLogService(),
            new StubTicketService(),
            maintenanceService,
            new NoOpHubContext());

        var action1 = new AdminAiPendingAction
        {
            ActionType = "CreateMaintenance",
            MaintenanceTitle = "Check UPS"
        };
        var action2 = new AdminAiPendingAction
        {
            ActionType = "CreateMaintenance",
            MaintenanceTitle = "Check UPS"
        };

        var res1 = await dispatcher.ExecutePendingActionAsync(action1, "admin-1");
        var res2 = await dispatcher.ExecutePendingActionAsync(action2, "admin-1");

        Assert.True(res1.IsSuccess);
        Assert.True(res2.IsSuccess);
        Assert.Equal(2, maintenanceService.CreateCount);
    }

    private sealed class StubPersistenceService : IAiPersistenceService
    {
        private readonly Dictionary<string, AdminAiExecuteActionResult> _store = new();
        public int SaveCount { get; private set; }

        public Task<AdminAiExecuteActionResult?> TryGetIdempotencyResultAsync(string key, CancellationToken ct = default)
            => Task.FromResult(_store.TryGetValue(key, out var val) ? val : null);

        public Task SaveIdempotencyResultAsync(string key, string actionType, AdminAiExecuteActionResult result, TimeSpan ttl, CancellationToken ct = default)
        {
            SaveCount++;
            _store[key] = result;
            return Task.CompletedTask;
        }

        public Task SaveTraceAsync(AiAgentTraceDto trace, CancellationToken ct = default) => Task.CompletedTask;
        public Task<List<AiAgentTraceDto>> GetRecentTracesAsync(int count = 30, CancellationToken ct = default) => Task.FromResult(new List<AiAgentTraceDto>());
        public Task<List<AiMemoryNoteDto>> GetRelevantMemoriesAsync(string scopeKey, int limit = 5, CancellationToken ct = default) => Task.FromResult(new List<AiMemoryNoteDto>());
        public Task UpsertMemoryNoteAsync(string scopeKey, string category, string content, CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task ExecutePendingActionAsync_WithPersistenceService_DeduplicatesAcrossInstances()
    {
        var persistence = new StubPersistenceService();
        var ticketService = new StubTicketService();

        var dispatcher1 = new AdminActionDispatcher(
            new MachineStateCache(), new StubActionLogService(), ticketService, new StubMaintenanceService(), new NoOpHubContext(), persistence: persistence);
        var dispatcher2 = new AdminActionDispatcher(
            new MachineStateCache(), new StubActionLogService(), ticketService, new StubMaintenanceService(), new NoOpHubContext(), persistence: persistence);

        var action = new AdminAiPendingAction
        {
            ActionType = "ResolveTicket",
            TicketId = 99,
            IdempotencyKey = Guid.NewGuid().ToString("N")
        };

        var r1 = await dispatcher1.ExecutePendingActionAsync(action, "admin-1");
        var r2 = await dispatcher2.ExecutePendingActionAsync(action, "admin-1");

        Assert.True(r1.IsSuccess);
        Assert.True(r2.IsSuccess);
        Assert.Equal(1, ticketService.ResolveCount);
        Assert.Equal(1, persistence.SaveCount);
    }
}
