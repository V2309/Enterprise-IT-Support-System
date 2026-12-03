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
        CancellationToken ct = default)
        => PostJsonAsync<KnowledgeAskRequest, KnowledgeAskResponseDto>(
            "/api/knowledge/ask",
            new KnowledgeAskRequest { Query = query, TopK = topK },
            ct);

    public Task<(bool Success, string? ErrorMessage, KnowledgeArticleDto? Data)> CreateArticleAsync(
        KnowledgeArticleUpsertRequest req, CancellationToken ct = default)
        => PostJsonAsync<KnowledgeArticleUpsertRequest, KnowledgeArticleDto>("/api/knowledge", req, ct);

    public Task<(bool Success, string? ErrorMessage, KnowledgeArticleDto? Data)> UpdateArticleAsync(
        Guid id, KnowledgeArticleUpsertRequest req, CancellationToken ct = default)
        => PutJsonAsync<KnowledgeArticleUpsertRequest, KnowledgeArticleDto>($"/api/knowledge/{id}", req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteArticleAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"/api/knowledge/{id}", ct);
}
