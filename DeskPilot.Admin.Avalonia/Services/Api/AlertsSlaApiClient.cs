using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public class AlertsSlaApiClient : ApiClientBase
{
    public AlertsSlaApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    // ==================== SLA POLICIES ====================

    public Task<List<SlaPolicyDto>> GetSlaPoliciesAsync(CancellationToken ct = default)
        => GetListAsync<SlaPolicyDto>("api/alerts-sla/sla-policies", ct);

    public Task<(bool Success, string? ErrorMessage, List<SlaPolicyDto>? Data)> UpdateSlaPoliciesAsync(
        List<SlaPolicyDto> policies, CancellationToken ct = default)
        => PutJsonAsync<UpdateSlaPoliciesRequest, List<SlaPolicyDto>>(
            "api/alerts-sla/sla-policies",
            new UpdateSlaPoliciesRequest { Policies = policies },
            ct);

    // ==================== ALERT RULES ====================

    public Task<List<AlertRuleDto>> GetAlertRulesAsync(CancellationToken ct = default)
        => GetListAsync<AlertRuleDto>("api/alerts-sla/rules", ct);

    public Task<(bool Success, string? ErrorMessage, AlertRuleDto? Data)> CreateAlertRuleAsync(
        AlertRuleUpsertRequest request, CancellationToken ct = default)
        => PostJsonAsync<AlertRuleUpsertRequest, AlertRuleDto>("api/alerts-sla/rules", request, ct);

    public Task<(bool Success, string? ErrorMessage, AlertRuleDto? Data)> UpdateAlertRuleAsync(
        Guid id, AlertRuleUpsertRequest request, CancellationToken ct = default)
        => PutJsonAsync<AlertRuleUpsertRequest, AlertRuleDto>($"api/alerts-sla/rules/{id}", request, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteAlertRuleAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"api/alerts-sla/rules/{id}", ct);

    // ==================== ALERT EVENTS ====================

    public Task<List<AlertEventDto>> GetAlertEventsAsync(int limit = 100, CancellationToken ct = default)
        => GetListAsync<AlertEventDto>($"api/alerts-sla/events?limit={limit}", ct);

    // ==================== EMAIL CONFIG ====================

    public async Task<EmailNotificationConfigDto?> GetEmailConfigAsync(CancellationToken ct = default)
    {
        try
        {
            return await Http.GetFromJsonAsync<EmailNotificationConfigDto>("api/alerts-sla/email-config", JsonOptions, ct);
        }
        catch
        {
            return null;
        }
    }

    public Task<(bool Success, string? ErrorMessage, EmailNotificationConfigDto? Data)> SaveEmailConfigAsync(
        EmailNotificationConfigDto config, CancellationToken ct = default)
        => PutJsonAsync<EmailNotificationConfigDto, EmailNotificationConfigDto>("api/alerts-sla/email-config", config, ct);

    public Task<(bool Success, string? ErrorMessage, TestEmailResultDto? Data)> SendTestEmailAsync(
        string? targetEmail, CancellationToken ct = default)
        => PostJsonAsync<TestEmailRequest, TestEmailResultDto>(
            "api/alerts-sla/email-config/test",
            new TestEmailRequest { TargetEmail = targetEmail },
            ct);

    // ==================== MANUAL RUNNERS ====================

    public async Task<(bool Success, string Message)> RunSlaScanAsync(CancellationToken ct = default)
    {
        var res = await Http.PostAsync("api/alerts-sla/run-sla-scan", null, ct);
        if (res.IsSuccessStatusCode)
        {
            try
            {
                var body = await res.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("message", out var msg))
                    return (true, msg.GetString() ?? "Đã quét SLA xong.");
            }
            catch { }
            return (true, "Đã quét SLA xong.");
        }
        return (false, await TryExtractErrorMessage(res, ct));
    }

    public async Task<(bool Success, string? ErrorMessage, ReminderRunResultDto? Data)> RunRemindersAsync(CancellationToken ct = default)
    {
        var res = await Http.PostAsync("api/alerts-sla/run-reminders", null, ct);
        if (res.IsSuccessStatusCode)
        {
            var data = await res.Content.ReadFromJsonAsync<ReminderRunResultDto>(JsonOptions, ct);
            return (true, null, data);
        }
        return (false, await TryExtractErrorMessage(res, ct), null);
    }

    // ==================== TICKET TRIAGE & ASSIGN & MACHINE CRITICAL ====================

    public Task<(bool Success, string? ErrorMessage, TicketDto? Data)> UpdateTicketTriageAsync(
        int ticketId, UpdateTicketTriageRequest request, CancellationToken ct = default)
        => PutJsonAsync<UpdateTicketTriageRequest, TicketDto>($"api/tickets/{ticketId}/triage", request, ct);

    public Task<(bool Success, string? ErrorMessage, TicketDto? Data)> AssignTicketAsync(
        int ticketId, Guid? userId, CancellationToken ct = default)
        => PostJsonAsync<AssignTicketRequest, TicketDto>(
            $"api/tickets/{ticketId}/assign",
            new AssignTicketRequest { AssignedToUserId = userId },
            ct);

    public async Task<(bool Success, string? ErrorMessage)> SetMachineCriticalAsync(
        string machineName, bool isCritical, CancellationToken ct = default)
    {
        var res = await Http.PutAsJsonAsync(
            $"api/machines/{Uri.EscapeDataString(machineName)}/critical",
            new SetMachineCriticalRequest { IsCritical = isCritical },
            JsonOptions,
            ct);
        if (res.IsSuccessStatusCode) return (true, null);
        return (false, await TryExtractErrorMessage(res, ct));
    }
}
