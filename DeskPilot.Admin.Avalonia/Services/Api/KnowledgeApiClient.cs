using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class KnowledgeApiClient : ApiClientBase
{
    public KnowledgeApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public Task<List<KnowledgeArticleDto>> GetArticlesAsync(
        string? category = null,
        bool? isActive = null,
        string? search = null,
        CancellationToken ct = default)
    {
        var url = BuildUrl("/api/knowledge", new[]
        {
            ("category", category != "Tất cả" && category != "All" ? category : null),
            ("isActive", isActive?.ToString()),
            ("search", search)
        });
        return GetListAsync<KnowledgeArticleDto>(url, ct);
    }

    public async Task<KnowledgeArticleDto?> GetArticleByIdAsync(Guid id, CancellationToken ct = default)
    {
        try
        {
            return await System.Net.Http.Json.HttpClientJsonExtensions.GetFromJsonAsync<KnowledgeArticleDto>(
                Http, $"/api/knowledge/{id}", JsonOptions, ct);
        }
        catch
        {
            return null;
        }
    }

    public Task<List<KnowledgeSearchHitDto>> SearchAsync(
        string query,
        int topK = 3,
        CancellationToken ct = default)
    {
        var url = BuildUrl("/api/knowledge/search", new (string Key, string? Value)[]
        {
            ("q", query),
            ("topK", topK.ToString())
        });
        return GetListAsync<KnowledgeSearchHitDto>(url, ct);
    }

    public Task<(bool Success, string? ErrorMessage, KnowledgeAskResponseDto? Data)> AskAsync(
        string query,
        int topK = 3,
        List<KnowledgeChatTurnDto>? history = null,
        CancellationToken ct = default)
        => PostJsonAsync<KnowledgeAskRequest, KnowledgeAskResponseDto>(
            "/api/knowledge/ask",
            new KnowledgeAskRequest { Query = query, TopK = topK, History = history },
            ct);

    /// <summary>
    /// Hỏi-đáp RAG dạng Streaming (SSE): đẩy từng mẩu chữ về onDelta ngay khi model sinh ra,
    /// tự động fallback về POST /api/knowledge/ask nếu kết nối không hỗ trợ SSE.
    /// </summary>
    public async Task<(bool Success, string? ErrorMessage, KnowledgeAskResponseDto? Data)> AskStreamAsync(
        string query,
        int topK,
        List<KnowledgeChatTurnDto>? history,
        Action<string>? onDelta,
        CancellationToken ct = default)
    {
        var reqBody = new KnowledgeAskRequest { Query = query, TopK = topK, History = history };
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/knowledge/ask/stream")
        {
            Content = System.Net.Http.Json.JsonContent.Create(reqBody, options: JsonOptions)
        };
        req.Headers.Accept.ParseAdd("text/event-stream");

        using var res = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!res.IsSuccessStatusCode)
        {
            if ((int)res.StatusCode == 404)
            {
                return await AskAsync(query, topK, history, ct);
            }
            var err = await TryExtractErrorMessage(res, ct);
            return (false, err, null);
        }

        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        using var reader = new System.IO.StreamReader(stream, System.Text.Encoding.UTF8);

        KnowledgeAskResponseDto? finalDto = null;
        string? streamErr = null;
        var accumulated = new System.Text.StringBuilder();

        string? line;
        while ((line = await reader.ReadLineAsync(ct)) != null)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;

            var payload = line[5..].Trim();
            if (payload.Length == 0) continue;

            KnowledgeAskStreamEventDto? evt;
            try
            {
                evt = JsonSerializer.Deserialize<KnowledgeAskStreamEventDto>(payload, JsonOptions);
            }
            catch
            {
                continue;
            }
            if (evt == null) continue;

            if (string.Equals(evt.Type, "delta", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(evt.Delta))
            {
                accumulated.Append(evt.Delta);
                onDelta?.Invoke(evt.Delta);
            }
            else if (string.Equals(evt.Type, "done", StringComparison.OrdinalIgnoreCase) && evt.Response != null)
            {
                finalDto = evt.Response;
            }
            else if (string.Equals(evt.Type, "error", StringComparison.OrdinalIgnoreCase))
            {
                streamErr = evt.Error ?? "Lỗi khi đọc luồng phản hồi RAG.";
            }
        }

        if (finalDto != null)
        {
            return (true, null, finalDto);
        }
        if (streamErr != null)
        {
            return (false, streamErr, null);
        }
        if (accumulated.Length > 0)
        {
            return (true, null, new KnowledgeAskResponseDto { Answer = accumulated.ToString() });
        }

        return (false, "Luồng phản hồi RAG kết thúc mà không có dữ liệu.", null);
    }

    public Task<(bool Success, string? ErrorMessage, KnowledgeArticleDto? Data)> CreateArticleAsync(
        KnowledgeArticleUpsertRequest req, CancellationToken ct = default)
        => PostJsonAsync<KnowledgeArticleUpsertRequest, KnowledgeArticleDto>("/api/knowledge", req, ct);

    public Task<(bool Success, string? ErrorMessage, KnowledgeArticleDto? Data)> UpdateArticleAsync(
        Guid id, KnowledgeArticleUpsertRequest req, CancellationToken ct = default)
        => PutJsonAsync<KnowledgeArticleUpsertRequest, KnowledgeArticleDto>($"/api/knowledge/{id}", req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteArticleAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"/api/knowledge/{id}", ct);
}
