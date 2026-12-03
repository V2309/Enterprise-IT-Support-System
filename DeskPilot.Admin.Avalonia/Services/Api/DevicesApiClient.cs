using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class DevicesApiClient : ApiClientBase
{
    public DevicesApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public Task<List<DeviceDto>> GetDevicesAsync(
        string? department = null,
        string? status = null,
        string? deviceType = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var url = BuildUrl("/api/devices", new[]
        {
            ("department", department != "Tất cả" ? department : null),
            ("status", status != "Tất cả" ? status : null),
            ("deviceType", deviceType != "Tất cả" ? deviceType : null),
            ("search", search)
        });
        return GetListAsync<DeviceDto>(url, ct);
    }

    public Task<(bool Success, string? ErrorMessage, DeviceDto? Data)> CreateDeviceAsync(
        DeviceUpsertRequest req, CancellationToken ct = default)
        => PostJsonAsync<DeviceUpsertRequest, DeviceDto>("/api/devices", req, ct);

    public Task<(bool Success, string? ErrorMessage, BulkImportResultDto? Data)> ImportDevicesAsync(
        List<DeviceUpsertRequest> requests, CancellationToken ct = default)
        => PostJsonAsync<List<DeviceUpsertRequest>, BulkImportResultDto>("/api/devices/import", requests, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceDto? Data)> UpdateDeviceAsync(
        Guid id, DeviceUpsertRequest req, CancellationToken ct = default)
        => PutJsonAsync<DeviceUpsertRequest, DeviceDto>($"/api/devices/{id}", req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteDeviceAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"/api/devices/{id}", ct);
}
