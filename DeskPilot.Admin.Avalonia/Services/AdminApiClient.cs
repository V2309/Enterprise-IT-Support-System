using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Admin.Avalonia.Services.Api;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services;

/// <summary>
/// Slim facade over domain-specific Admin API clients, sharing one HttpClient.
/// </summary>
public class AdminApiClient
{
    private readonly HttpClient _http;

    public DevicesApiClient Devices { get; }
    public ToolsApiClient Tools { get; }
    public MaintenanceApiClient Maintenance { get; }
    public DeviceBorrowsApiClient DeviceBorrows { get; }
    public ChatApiClient Chat { get; }
    public AdminAiApiClient Ai { get; }
    public KnowledgeApiClient Knowledge { get; }
    public AuthApiClient Auth { get; }
    public ReportsApiClient Reports { get; }
    public AlertsSlaApiClient AlertsSla { get; }

    public AdminApiClient(string serverUrl, string apiKey)
    {
        _http = ApiClientBase.CreateHttpClient(serverUrl, apiKey);
        var jsonOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };

        Devices = new DevicesApiClient(_http, jsonOptions);
        Tools = new ToolsApiClient(_http, jsonOptions);
        Maintenance = new MaintenanceApiClient(_http, jsonOptions);
        DeviceBorrows = new DeviceBorrowsApiClient(_http, jsonOptions);
        Chat = new ChatApiClient(_http, jsonOptions);
        Ai = new AdminAiApiClient(_http, jsonOptions);
        Knowledge = new KnowledgeApiClient(_http, jsonOptions);
        Auth = new AuthApiClient(_http, jsonOptions);
        Reports = new ReportsApiClient(_http, jsonOptions);
        AlertsSla = new AlertsSlaApiClient(_http, jsonOptions);
    }

    public void SetBearerToken(string? jwtToken)
    {
        _http.DefaultRequestHeaders.Authorization = string.IsNullOrWhiteSpace(jwtToken)
            ? null
            : new AuthenticationHeaderValue("Bearer", jwtToken);
    }

    // Devices
    public Task<List<DeviceDto>> GetDevicesAsync(string? department = null, string? status = null, string? deviceType = null, string? search = null, CancellationToken ct = default)
        => Devices.GetDevicesAsync(department, status, deviceType, search, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceDto? Data)> CreateDeviceAsync(DeviceUpsertRequest req, CancellationToken ct = default)
        => Devices.CreateDeviceAsync(req, ct);

    public Task<(bool Success, string? ErrorMessage, BulkImportResultDto? Data)> ImportDevicesAsync(List<DeviceUpsertRequest> requests, CancellationToken ct = default)
        => Devices.ImportDevicesAsync(requests, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceDto? Data)> UpdateDeviceAsync(Guid id, DeviceUpsertRequest req, CancellationToken ct = default)
        => Devices.UpdateDeviceAsync(id, req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteDeviceAsync(Guid id, CancellationToken ct = default)
        => Devices.DeleteDeviceAsync(id, ct);

    // Tools
    public Task<List<ToolDto>> GetToolsAsync(string? category = null, bool? isActive = null, string? search = null, CancellationToken ct = default)
        => Tools.GetToolsAsync(category, isActive, search, ct);

    public Task<(bool Success, string? ErrorMessage, ToolDto? Data)> CreateToolAsync(ToolUpsertRequest req, CancellationToken ct = default)
        => Tools.CreateToolAsync(req, ct);

    public Task<(bool Success, string? ErrorMessage, BulkImportResultDto? Data)> ImportToolsAsync(List<ToolUpsertRequest> requests, CancellationToken ct = default)
        => Tools.ImportToolsAsync(requests, ct);

    public Task<(bool Success, string? ErrorMessage, ToolDto? Data)> UpdateToolAsync(Guid id, ToolUpsertRequest req, CancellationToken ct = default)
        => Tools.UpdateToolAsync(id, req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteToolAsync(Guid id, CancellationToken ct = default)
        => Tools.DeleteToolAsync(id, ct);

    // Maintenance
    public Task<List<MaintenanceScheduleDto>> GetMaintenanceSchedulesAsync(string? status = null, string? department = null, Guid? deviceId = null, string? search = null, bool? isOverdue = null, CancellationToken ct = default)
        => Maintenance.GetSchedulesAsync(status, department, deviceId, search, isOverdue, ct);

    public Task<(bool Success, string? ErrorMessage, MaintenanceScheduleDto? Data)> CreateMaintenanceScheduleAsync(MaintenanceScheduleUpsertRequest req, CancellationToken ct = default)
        => Maintenance.CreateScheduleAsync(req, ct);

    public Task<(bool Success, string? ErrorMessage, MaintenanceScheduleDto? Data)> UpdateMaintenanceScheduleAsync(Guid id, MaintenanceScheduleUpsertRequest req, CancellationToken ct = default)
        => Maintenance.UpdateScheduleAsync(id, req, ct);

    public Task<(bool Success, string? ErrorMessage, MaintenanceScheduleDto? Data)> CompleteMaintenanceScheduleAsync(Guid id, CompleteMaintenanceRequest req, CancellationToken ct = default)
        => Maintenance.CompleteScheduleAsync(id, req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteMaintenanceScheduleAsync(Guid id, CancellationToken ct = default)
        => Maintenance.DeleteScheduleAsync(id, ct);

    // Chat
    public Task<(bool Success, string? ErrorMessage, string? Url)> UploadChatImageStreamAsync(Stream stream, string fileName, CancellationToken ct = default)
        => Chat.UploadChatImageStreamAsync(stream, fileName, ct);

    public Task<(bool Success, string? ErrorMessage, string? Url)> UploadChatImageAsync(string filePath, CancellationToken ct = default)
        => Chat.UploadChatImageAsync(filePath, ct);

    // Device Borrows
    public Task<List<DeviceBorrowRecordDto>> GetDeviceBorrowsAsync(string? status = null, string? department = null, bool? overdueOnly = null, string? search = null, CancellationToken ct = default)
        => DeviceBorrows.GetDeviceBorrowsAsync(status, department, overdueOnly, search, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceBorrowRecordDto? Data)> BorrowDeviceAsync(BorrowDeviceRequest req, CancellationToken ct = default)
        => DeviceBorrows.BorrowDeviceAsync(req, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceBorrowRecordDto? Data)> ApproveDeviceBorrowAsync(Guid id, ApproveBorrowRequest? req = null, CancellationToken ct = default)
        => DeviceBorrows.ApproveDeviceBorrowAsync(id, req, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceBorrowRecordDto? Data)> RejectDeviceBorrowAsync(Guid id, RejectBorrowRequest req, CancellationToken ct = default)
        => DeviceBorrows.RejectDeviceBorrowAsync(id, req, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceBorrowRecordDto? Data)> ReturnDeviceAsync(Guid id, ReturnDeviceRequest req, CancellationToken ct = default)
        => DeviceBorrows.ReturnDeviceAsync(id, req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteDeviceBorrowAsync(Guid id, CancellationToken ct = default)
        => DeviceBorrows.DeleteDeviceBorrowAsync(id, ct);

    // AI Copilot
    public Task<AdminAiQueryResponse> SendAdminAiCommandAsync(string prompt, CancellationToken ct = default)
        => Ai.SendAdminAiCommandAsync(prompt, ct);

    public Task<AdminAiExecuteActionResult> ExecuteAiActionAsync(AdminAiPendingAction action, CancellationToken ct = default)
        => Ai.ExecuteAiActionAsync(action, ct);

    public Task<List<AiAgentTraceDto>> GetAiTracesAsync(int count = 30, CancellationToken ct = default)
        => Ai.GetTracesAsync(count, ct);

    // Tickets
    public async Task<bool> MarkAllTicketsAsReadAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsync("api/tickets/read-all", null, ct);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public async Task<CsatSummaryDto?> GetCsatSummaryAsync(int days = 30, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"api/tickets/csat?days={days}", ct);
            if (!resp.IsSuccessStatusCode) return null;
            var json = await resp.Content.ReadAsStringAsync(ct);
            return JsonSerializer.Deserialize<CsatSummaryDto>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch
        {
            return null;
        }
    }
}
