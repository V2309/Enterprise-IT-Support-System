using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class MaintenanceApiClient : ApiClientBase
{
    public MaintenanceApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public Task<List<MaintenanceScheduleDto>> GetSchedulesAsync(
        string? status = null,
        string? department = null,
        Guid? deviceId = null,
        string? search = null,
        bool? isOverdue = null,
        CancellationToken ct = default)
    {
        var url = BuildUrl("/api/maintenance", new[]
        {
            ("status", status != "Tất cả" ? status : null),
            ("department", department != "Tất cả" ? department : null),
            ("deviceId", deviceId?.ToString()),
            ("search", search),
            ("isOverdue", isOverdue?.ToString())
        });
        return GetListAsync<MaintenanceScheduleDto>(url, ct);
    }

    public Task<(bool Success, string? ErrorMessage, MaintenanceScheduleDto? Data)> CreateScheduleAsync(
        MaintenanceScheduleUpsertRequest req, CancellationToken ct = default)
        => PostJsonAsync<MaintenanceScheduleUpsertRequest, MaintenanceScheduleDto>("/api/maintenance", req, ct);

    public Task<(bool Success, string? ErrorMessage, MaintenanceScheduleDto? Data)> UpdateScheduleAsync(
        Guid id, MaintenanceScheduleUpsertRequest req, CancellationToken ct = default)
        => PutJsonAsync<MaintenanceScheduleUpsertRequest, MaintenanceScheduleDto>($"/api/maintenance/{id}", req, ct);

    public Task<(bool Success, string? ErrorMessage, MaintenanceScheduleDto? Data)> CompleteScheduleAsync(
        Guid id, CompleteMaintenanceRequest req, CancellationToken ct = default)
        => PostJsonAsync<CompleteMaintenanceRequest, MaintenanceScheduleDto>($"/api/maintenance/{id}/complete", req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteScheduleAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"/api/maintenance/{id}", ct);
}
