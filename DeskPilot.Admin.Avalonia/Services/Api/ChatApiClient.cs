using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class ChatApiClient : ApiClientBase
{
    public ChatApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public async Task<(bool Success, string? ErrorMessage, string? Url)> UploadChatImageStreamAsync(
        Stream stream, string fileName, CancellationToken ct = default)
    {
        try
        {
            using var form = new MultipartFormDataContent();
            var streamContent = new StreamContent(stream);
            form.Add(streamContent, "file", fileName);

            var res = await Http.PostAsync("/api/chat/upload", form, ct);
            var content = await res.Content.ReadAsStringAsync(ct);

            if (!res.IsSuccessStatusCode)
                return (false, $"Lỗi server ({res.StatusCode}): {content}", null);

            using var doc = JsonDocument.Parse(content);
            if (doc.RootElement.TryGetProperty("url", out var urlEl))
            {
                return (true, null, urlEl.GetString());
            }

            return (false, "Không tìm thấy URL hình ảnh trong phản hồi.", null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message, null);
        }
    }

    public async Task<(bool Success, string? ErrorMessage, string? Url)> UploadChatImageAsync(
        string filePath, CancellationToken ct = default)
    {
        if (!File.Exists(filePath))
            return (false, "File không tồn tại.", null);

        using var stream = File.OpenRead(filePath);
        return await UploadChatImageStreamAsync(stream, Path.GetFileName(filePath), ct);
    }
}
