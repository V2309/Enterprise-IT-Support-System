using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class ReportsApiClient : ApiClientBase
{
    public ReportsApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public async Task<(bool Success, string? ErrorMessage, byte[]? Content, string? FileName)> DownloadCsvAsync(
        string section = "all", int days = 30, CancellationToken ct = default)
    {
        var url = $"api/reports/export/csv?section={Uri.EscapeDataString(section)}&days={days}";
        return await DownloadFileAsync(url, $"DeskPilot-Report-{section}.csv", ct);
    }

    public async Task<(bool Success, string? ErrorMessage, byte[]? Content, string? FileName)> DownloadHtmlReportAsync(
        int days = 30, CancellationToken ct = default)
    {
        var url = $"api/reports/export/html?days={days}";
        return await DownloadFileAsync(url, "DeskPilot-BaoCao.html", ct);
    }

    public Task<(bool Success, string? ErrorMessage, ReminderRunResultDto? Data)> RunMaintenanceRemindersAsync(
        CancellationToken ct = default)
        => PostJsonAsync<object, ReminderRunResultDto>("api/maintenance/run-reminders", new { }, ct);

    private async Task<(bool Success, string? ErrorMessage, byte[]? Content, string? FileName)> DownloadFileAsync(
        string url, string fallbackFileName, CancellationToken ct)
    {
        using var res = await Http.GetAsync(url, ct);
        if (!res.IsSuccessStatusCode)
        {
            var err = await TryExtractErrorMessage(res, ct);
            return (false, err, null, null);
        }

        var bytes = await res.Content.ReadAsByteArrayAsync(ct);
        var fileName = res.Content.Headers.ContentDisposition?.FileNameStar
            ?? res.Content.Headers.ContentDisposition?.FileName?.Trim('"')
            ?? fallbackFileName;
        return (true, null, bytes, fileName);
    }
}
