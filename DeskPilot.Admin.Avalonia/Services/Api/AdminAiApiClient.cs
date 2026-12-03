using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class AdminAiApiClient : ApiClientBase
{
    public AdminAiApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public async Task<AdminAiQueryResponse> SendAdminAiCommandAsync(string prompt, CancellationToken ct = default)
    {
        var (success, err, data) = await PostJsonAsync<AdminAiQueryRequest, AdminAiQueryResponse>(
            "/api/ai/admin-command",
            new AdminAiQueryRequest { Prompt = prompt },
            ct);

        if (success)
        {
            return data ?? new AdminAiQueryResponse { IsSuccess = false, ErrorMessage = "Phản hồi rỗng." };
        }

        return new AdminAiQueryResponse { IsSuccess = false, ErrorMessage = err };
    }

    public async Task<AdminAiExecuteActionResult> ExecuteAiActionAsync(
        AdminAiPendingAction action, CancellationToken ct = default)
    {
        var (success, err, data) = await PostJsonAsync<AdminAiPendingAction, AdminAiExecuteActionResult>(
            "/api/ai/execute-action",
            action,
            ct);

        if (success)
        {
            return data ?? new AdminAiExecuteActionResult { IsSuccess = false, Message = "Phản hồi rỗng." };
        }

        return new AdminAiExecuteActionResult { IsSuccess = false, Message = err ?? "Lỗi thực thi." };
    }

    public Task<List<AiAgentTraceDto>> GetTracesAsync(int count = 30, CancellationToken ct = default)
        => GetListAsync<AiAgentTraceDto>($"/api/ai/traces?count={count}", ct);
}
