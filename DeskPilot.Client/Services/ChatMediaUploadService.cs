using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared;

namespace DeskPilot.Client.Services
{
    public sealed class ChatMediaUploadService
    {
        private static readonly HttpClient SharedHttpClient = new();
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly ClientSettings _settings;

        public ChatMediaUploadService(ClientSettings settings)
        {
            _settings = settings;
        }

        public Task<string> UploadImageStreamAsync(
            Stream stream,
            string fileName,
            CancellationToken cancellationToken = default)
            => UploadToEndpointAsync("/api/chat/upload", stream, fileName, cancellationToken);

        public Task<string> UploadScreenshotStreamAsync(
            Stream stream,
            string fileName,
            CancellationToken cancellationToken = default)
            => UploadToEndpointAsync("/api/machines/screenshot-upload", stream, fileName, cancellationToken);

        private async Task<string> UploadToEndpointAsync(
            string relativePath,
            Stream stream,
            string fileName,
            CancellationToken cancellationToken)
        {
            var uploadEndpoint = $"{_settings.ServerBaseUrl.TrimEnd('/')}{relativePath}";

            using var form = new MultipartFormDataContent();
            using var streamContent = new StreamContent(stream);
            form.Add(streamContent, "file", fileName);

            using var request = new HttpRequestMessage(HttpMethod.Post, uploadEndpoint)
            {
                Content = form
            };

            if (!string.IsNullOrWhiteSpace(_settings.ApiKey))
            {
                request.Headers.Add(HubHeaders.ApiKey, _settings.ApiKey);
            }

            using var response = await SharedHttpClient.SendAsync(request, cancellationToken);
            var content = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException(
                    $"Lỗi khi tải ảnh lên server: {response.StatusCode} - {content}");
            }

            var payload = JsonSerializer.Deserialize<UploadImageResponse>(content, JsonOptions);
            if (!string.IsNullOrWhiteSpace(payload?.Url))
            {
                return payload.Url;
            }

            throw new InvalidOperationException("Server không trả về URL hình ảnh hợp lệ.");
        }

        public async Task<string> UploadImageAsync(
            string filePath,
            CancellationToken cancellationToken = default)
        {
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("File hình ảnh không tồn tại.", filePath);
            }

            await using var fileStream = File.OpenRead(filePath);
            return await UploadImageStreamAsync(fileStream, Path.GetFileName(filePath), cancellationToken);
        }

        private sealed record UploadImageResponse(string? Url);
    }
}
