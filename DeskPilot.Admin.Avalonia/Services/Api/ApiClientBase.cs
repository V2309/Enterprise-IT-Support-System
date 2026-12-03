using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared;

namespace DeskPilot.Admin.Avalonia.Services.Api;

/// <summary>
/// Shared HTTP/JSON transport base for Admin API domain clients.
/// </summary>
public abstract class ApiClientBase
{
    protected readonly HttpClient Http;
    protected readonly JsonSerializerOptions JsonOptions;

    protected ApiClientBase(HttpClient http, JsonSerializerOptions? jsonOptions = null)
    {
        Http = http;
        JsonOptions = jsonOptions ?? new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };
    }

    public static HttpClient CreateHttpClient(string serverUrl, string apiKey)
    {
        var uri = new Uri(serverUrl);
        var baseUri = $"{uri.Scheme}://{uri.Authority}";

        var http = new HttpClient
        {
            BaseAddress = new Uri(baseUri),
            Timeout = TimeSpan.FromSeconds(75)
        };

        if (!string.IsNullOrEmpty(apiKey))
        {
            http.DefaultRequestHeaders.Add(HubHeaders.ApiKey, apiKey);
        }

        return http;
    }

    protected static string BuildUrl(string path, IEnumerable<(string Key, string? Value)> queryParams)
    {
        var query = new List<string>();
        foreach (var (key, value) in queryParams)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                query.Add($"{key}={Uri.EscapeDataString(value)}");
            }
        }

        return query.Count > 0 ? $"{path}?{string.Join("&", query)}" : path;
    }

    protected async Task<List<T>> GetListAsync<T>(string url, CancellationToken ct = default)
    {
        var res = await Http.GetFromJsonAsync<List<T>>(url, JsonOptions, ct);
        return res ?? new List<T>();
    }

    protected async Task<(bool Success, string? ErrorMessage, TRes? Data)> PostJsonAsync<TReq, TRes>(
        string url, TReq req, CancellationToken ct = default)
    {
        var res = await Http.PostAsJsonAsync(url, req, JsonOptions, ct);
        if (res.IsSuccessStatusCode)
        {
            var data = await res.Content.ReadFromJsonAsync<TRes>(JsonOptions, ct);
            return (true, null, data);
        }

        var err = await TryExtractErrorMessage(res, ct);
        return (false, err, default);
    }

    protected async Task<(bool Success, string? ErrorMessage, TRes? Data)> PutJsonAsync<TReq, TRes>(
        string url, TReq req, CancellationToken ct = default)
    {
        var res = await Http.PutAsJsonAsync(url, req, JsonOptions, ct);
        if (res.IsSuccessStatusCode)
        {
            var data = await res.Content.ReadFromJsonAsync<TRes>(JsonOptions, ct);
            return (true, null, data);
        }

        var err = await TryExtractErrorMessage(res, ct);
        return (false, err, default);
    }

    protected async Task<(bool Success, string? ErrorMessage)> DeleteAsync(string url, CancellationToken ct = default)
    {
        var res = await Http.DeleteAsync(url, ct);
        if (res.IsSuccessStatusCode) return (true, null);

        var err = await TryExtractErrorMessage(res, ct);
        return (false, err);
    }

    protected static async Task<string> TryExtractErrorMessage(HttpResponseMessage res, CancellationToken ct)
    {
        try
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("message", out var msg))
            {
                return msg.GetString() ?? $"Lỗi {(int)res.StatusCode}: {res.ReasonPhrase}";
            }
        }
        catch { }

        return $"Lỗi {(int)res.StatusCode}: {res.ReasonPhrase}";
    }
}
