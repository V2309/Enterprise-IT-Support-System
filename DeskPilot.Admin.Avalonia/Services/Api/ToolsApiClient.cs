using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class ToolsApiClient : ApiClientBase
{
    public ToolsApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public Task<List<ToolDto>> GetToolsAsync(
        string? category = null,
        bool? isActive = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var url = BuildUrl("/api/tools", new[]
        {
            ("category", category != "Tất cả" ? category : null),
            ("isActive", isActive?.ToString()),
            ("search", search)
        });
        return GetListAsync<ToolDto>(url, ct);
    }

    public Task<(bool Success, string? ErrorMessage, ToolDto? Data)> CreateToolAsync(
        ToolUpsertRequest req, CancellationToken ct = default)
        => PostJsonAsync<ToolUpsertRequest, ToolDto>("/api/tools", req, ct);

    public Task<(bool Success, string? ErrorMessage, BulkImportResultDto? Data)> ImportToolsAsync(
        List<ToolUpsertRequest> requests, CancellationToken ct = default)
        => PostJsonAsync<List<ToolUpsertRequest>, BulkImportResultDto>("/api/tools/import", requests, ct);

    public Task<(bool Success, string? ErrorMessage, ToolDto? Data)> UpdateToolAsync(
        Guid id, ToolUpsertRequest req, CancellationToken ct = default)
        => PutJsonAsync<ToolUpsertRequest, ToolDto>($"/api/tools/{id}", req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteToolAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"/api/tools/{id}", ct);
}
