using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.AlertsSla
{
    public interface ISlaAlertService
    {
        Task EnsureSeedDefaultsAsync(CancellationToken ct = default);

        // SLA Policies
        Task<List<SlaPolicyDto>> GetSlaPoliciesAsync(CancellationToken ct = default);
        Task<Dictionary<TicketPriority, SlaPolicy>> GetSlaPolicyMapAsync(CancellationToken ct = default);
        Task<List<SlaPolicyDto>> UpdateSlaPoliciesAsync(List<SlaPolicyDto> policies, CancellationToken ct = default);

        // Alert Rules
        Task<List<AlertRuleDto>> GetAlertRulesAsync(CancellationToken ct = default);
        Task<List<AlertRule>> GetEnabledAlertRuleEntitiesAsync(CancellationToken ct = default);
        Task<AlertRuleDto> CreateAlertRuleAsync(AlertRuleUpsertRequest request, CancellationToken ct = default);
        Task<AlertRuleDto?> UpdateAlertRuleAsync(Guid id, AlertRuleUpsertRequest request, CancellationToken ct = default);
        Task<bool> DeleteAlertRuleAsync(Guid id, CancellationToken ct = default);

        // Alert Events
        Task<List<AlertEventDto>> GetRecentAlertEventsAsync(int limit = 100, CancellationToken ct = default);
        Task<AlertEventDto> RecordAlertEventAsync(AlertEvent entity, CancellationToken ct = default);
    }
}
