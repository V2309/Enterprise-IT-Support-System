using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class DeviceBorrowsApiClient : ApiClientBase
{
    public DeviceBorrowsApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public Task<List<DeviceBorrowRecordDto>> GetDeviceBorrowsAsync(
        string? status = null,
        string? department = null,
        bool? overdueOnly = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var url = BuildUrl("/api/deviceborrows", new[]
        {
            ("status", status != "Tất cả" ? status : null),
            ("department", department != "Tất cả" ? department : null),
            ("overdueOnly", overdueOnly == true ? "true" : null),
            ("search", search)
        });
        return GetListAsync<DeviceBorrowRecordDto>(url, ct);
    }

    public Task<(bool Success, string? ErrorMessage, DeviceBorrowRecordDto? Data)> BorrowDeviceAsync(
        BorrowDeviceRequest req, CancellationToken ct = default)
        => PostJsonAsync<BorrowDeviceRequest, DeviceBorrowRecordDto>("/api/deviceborrows", req, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceBorrowRecordDto? Data)> ApproveDeviceBorrowAsync(
        Guid id, ApproveBorrowRequest? req = null, CancellationToken ct = default)
        => PostJsonAsync<ApproveBorrowRequest, DeviceBorrowRecordDto>($"/api/deviceborrows/{id}/approve", req ?? new ApproveBorrowRequest(), ct);

    public Task<(bool Success, string? ErrorMessage, DeviceBorrowRecordDto? Data)> RejectDeviceBorrowAsync(
        Guid id, RejectBorrowRequest req, CancellationToken ct = default)
        => PostJsonAsync<RejectBorrowRequest, DeviceBorrowRecordDto>($"/api/deviceborrows/{id}/reject", req, ct);

    public Task<(bool Success, string? ErrorMessage, DeviceBorrowRecordDto? Data)> ReturnDeviceAsync(
        Guid id, ReturnDeviceRequest req, CancellationToken ct = default)
        => PostJsonAsync<ReturnDeviceRequest, DeviceBorrowRecordDto>($"/api/deviceborrows/{id}/return", req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteDeviceBorrowAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"/api/deviceborrows/{id}", ct);
}
