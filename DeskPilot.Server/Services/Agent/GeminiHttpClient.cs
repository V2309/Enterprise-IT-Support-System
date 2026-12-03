using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskPilot.Server.Services.Agent
{
    public record GeminiCallResult(
        bool IsSuccess,
        JsonNode? Payload,
        int StatusCode,
        string? UserError,
        string ModelUsed,
        long LatencyMs,
        int PromptTokens,
        int OutputTokens);

    /// <summary>
    /// Low-level HTTP transport for Gemini generateContent with retry/backoff, per-attempt timeout,
    /// token/latency telemetry, and safe vision image fetching.
    /// </summary>
    public class GeminiHttpClient
    {
        private const int MaxImageBytes = 4 * 1024 * 1024;
        private readonly HttpClient _http;
        private readonly GeminiOptions _options;
        private readonly ILogger<GeminiHttpClient> _logger;
        private readonly OpenAiFallbackClient? _openAiFallback;

        public GeminiHttpClient(
            HttpClient http,
            IOptions<GeminiOptions> options,
            ILogger<GeminiHttpClient> logger,
            OpenAiFallbackClient? openAiFallback = null)
        {
            _http = http;
            _options = options.Value;
            _logger = logger;
            _openAiFallback = openAiFallback;
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.ApiKey) || (_openAiFallback?.IsConfigured == true);

        public virtual async Task<GeminiCallResult> CallGeminiAsync(
            string systemPrompt,
            JsonArray contents,
            JsonArray tools,
            string traceId,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(_options.ApiKey) && _openAiFallback?.IsConfigured == true)
            {
                _logger.LogInformation("[AgentTrace:{TraceId}] fallback_triggered provider=openai reason=gemini_unconfigured", traceId);
                return await _openAiFallback.CallAsync(systemPrompt, contents, tools, traceId, ct);
            }
            var payloadJson = new JsonObject
            {
                ["systemInstruction"] = new JsonObject
                {
                    ["parts"] = new JsonArray { new JsonObject { ["text"] = systemPrompt } }
                },
                ["contents"] = contents.DeepClone(),
                ["tools"] = tools.DeepClone(),
                ["generationConfig"] = new JsonObject
                {
                    ["temperature"] = 0.3,
                    ["maxOutputTokens"] = 1024
                }
            }.ToJsonString();

            var modelsToTry = new List<string> { _options.Model };
            if (_options.FallbackModels != null)
            {
                foreach (var fb in _options.FallbackModels)
                {
                    if (!string.IsNullOrWhiteSpace(fb) && !modelsToTry.Contains(fb, StringComparer.OrdinalIgnoreCase))
                        modelsToTry.Add(fb.Trim());
                }
            }

            int maxRetries = Math.Clamp(_options.MaxRetriesPerModel, 0, 4);
            int attemptTimeoutSec = Math.Clamp(_options.AttemptTimeoutSeconds, 5, 60);
            int lastStatus = 0;
            string? lastUserError = null;
            long totalLatencyMs = 0;

            foreach (var model in modelsToTry)
            {
                for (int attempt = 0; attempt <= maxRetries; attempt++)
                {
                    var sw = Stopwatch.StartNew();
                    var url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent";
                    using var req = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
                    };
                    req.Headers.Add("x-goog-api-key", _options.ApiKey);

                    using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    attemptCts.CancelAfter(TimeSpan.FromSeconds(attemptTimeoutSec));

                    try
                    {
                        using var res = await _http.SendAsync(req, attemptCts.Token);
                        var body = await res.Content.ReadAsStringAsync(ct);
                        sw.Stop();
                        totalLatencyMs += sw.ElapsedMilliseconds;
                        lastStatus = (int)res.StatusCode;

                        if (res.IsSuccessStatusCode)
                        {
                            var parsed = JsonNode.Parse(body);
                            var usage = parsed?["usageMetadata"];
                            int promptTokens = usage?["promptTokenCount"]?.GetValue<int>() ?? 0;
                            int outputTokens = usage?["candidatesTokenCount"]?.GetValue<int>() ?? 0;

                            _logger.LogInformation(
                                "[AgentTrace:{TraceId}] model_called model={Model} status=200 latency_ms={Latency} prompt_tokens={PromptTokens} output_tokens={OutputTokens}",
                                traceId, model, sw.ElapsedMilliseconds, promptTokens, outputTokens);

                            return new GeminiCallResult(true, parsed, 200, null, model, totalLatencyMs, promptTokens, outputTokens);
                        }

                        _logger.LogWarning(
                            "[AgentTrace:{TraceId}] model_called model={Model} attempt={Attempt} status={Status} latency_ms={Latency} body={Body}",
                            traceId, model, attempt + 1, lastStatus, sw.ElapsedMilliseconds, body.Length > 300 ? body[..300] : body);

                        lastUserError = MapStatusToUserError(lastStatus);

                        // Nếu gặp lỗi 404 (model không tồn tại/ngừng hỗ trợ) hoặc 400 -> bỏ retry model này, nhảy ngay sang model fallback (vd: gemini-2.5-flash)
                        if (lastStatus is not (429 or 500 or 503 or 504))
                        {
                            break;
                        }
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        sw.Stop();
                        totalLatencyMs += sw.ElapsedMilliseconds;
                        lastStatus = 504;
                        lastUserError = "Kết nối tới Gemini AI bị quá thời gian chờ (Timeout), vui lòng thử lại.";
                        _logger.LogWarning("[AgentTrace:{TraceId}] model_timeout model={Model} attempt={Attempt} after_ms={Latency}",
                            traceId, model, attempt + 1, sw.ElapsedMilliseconds);
                    }
                    catch (HttpRequestException ex)
                    {
                        sw.Stop();
                        totalLatencyMs += sw.ElapsedMilliseconds;
                        lastStatus = 503;
                        lastUserError = "Không thể kết nối tới máy chủ Gemini AI.";
                        _logger.LogWarning(ex, "[AgentTrace:{TraceId}] model_http_error model={Model} attempt={Attempt}",
                            traceId, model, attempt + 1);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        sw.Stop();
                        totalLatencyMs += sw.ElapsedMilliseconds;
                        _logger.LogError(ex, "[AgentTrace:{TraceId}] model_unexpected_error model={Model}", traceId, model);
                        return new GeminiCallResult(false, null, 500, "Lỗi nội bộ khi gọi AI Agent.", model, totalLatencyMs, 0, 0);
                    }

                    if (attempt < maxRetries)
                    {
                        int backoffMs = (int)(1000 * Math.Pow(2, attempt)) + Random.Shared.Next(100, 450);
                        await Task.Delay(backoffMs, ct);
                    }
                }
            }

            if (_openAiFallback?.IsConfigured == true)
            {
                _logger.LogWarning("[AgentTrace:{TraceId}] fallback_triggered provider=openai reason=gemini_exhausted last_status={Status}",
                    traceId, lastStatus);
                var fallbackRes = await _openAiFallback.CallAsync(systemPrompt, contents, tools, traceId, ct);
                return fallbackRes with { LatencyMs = totalLatencyMs + fallbackRes.LatencyMs };
            }

            return new GeminiCallResult(
                false,
                null,
                lastStatus,
                lastUserError ?? "Không nhận được phản hồi từ Gemini API.",
                modelsToTry[^1],
                totalLatencyMs,
                0,
                0);
        }

        private static string MapStatusToUserError(int statusCode) => statusCode switch
        {
            503 => "Máy chủ Gemini đang quá tải tạm thời (503). Vui lòng thử lại sau vài giây.",
            429 => "Đã vượt giới hạn lượt gọi Gemini API (429). Vui lòng đợi một lát rồi thử lại.",
            401 or 403 => "Gemini API Key không hợp lệ hoặc không có quyền truy cập.",
            404 => "Model Gemini được cấu hình không tồn tại hoặc đã ngừng hỗ trợ (404).",
            504 => "Máy chủ Gemini phản hồi quá chậm (504 Timeout).",
            _ => $"Lỗi từ Gemini API (HTTP {statusCode})."
        };

        public virtual async Task<JsonObject?> TryDownloadImageAsInlineDataAsync(string imageUrl, CancellationToken ct)
        {
            if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp) ||
                uri.IsLoopback)
            {
                _logger.LogWarning("[Gemini Vision] Rejected unsafe image URL: {Url}", imageUrl);
                return null;
            }

            try
            {
                using var res = await _http.GetAsync(uri, ct);
                if (!res.IsSuccessStatusCode) return null;

                var mimeType = res.Content.Headers.ContentType?.MediaType ?? string.Empty;
                if (!mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("[Gemini Vision] Non-image content-type {Mime} for {Url}", mimeType, imageUrl);
                    return null;
                }

                var bytes = await res.Content.ReadAsByteArrayAsync(ct);
                if (bytes.Length == 0 || bytes.Length > MaxImageBytes) return null;

                return new JsonObject
                {
                    ["mime_type"] = mimeType,
                    ["data"] = Convert.ToBase64String(bytes)
                };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[Gemini Vision] Không tải được ảnh từ {Url}", imageUrl);
                return null;
            }
        }

        /// <summary>
        /// Tạo vector embedding cho Hybrid RAG (Feature #56). Trả về null nếu chưa cấu hình hoặc API lỗi để fallback sang tìm kiếm từ khóa.
        /// </summary>
        public virtual async Task<float[]?> TryGetEmbeddingAsync(string text, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(_options.ApiKey) || string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var trimmed = text.Length > 4000 ? text[..4000] : text;
            var payload = new JsonObject
            {
                ["content"] = new JsonObject
                {
                    ["parts"] = new JsonArray { new JsonObject { ["text"] = trimmed } }
                }
            }.ToJsonString();

            var embeddingModels = new[] { "text-embedding-004", "gemini-embedding-001" };
            foreach (var model in embeddingModels)
            {
                try
                {
                    var url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:embedContent";
                    using var req = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(payload, Encoding.UTF8, "application/json")
                    };
                    req.Headers.Add("x-goog-api-key", _options.ApiKey);

                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

                    using var res = await _http.SendAsync(req, timeoutCts.Token);
                    if (!res.IsSuccessStatusCode) continue;

                    var body = await res.Content.ReadAsStringAsync(ct);
                    var parsed = JsonNode.Parse(body);
                    var values = parsed?["embedding"]?["values"]?.AsArray();
                    if (values == null || values.Count == 0) continue;

                    var vector = new float[values.Count];
                    for (int i = 0; i < values.Count; i++)
                    {
                        vector[i] = values[i]?.GetValue<float>() ?? 0f;
                    }
                    return vector;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogDebug(ex, "[Gemini Embedding] Model {Model} không khả dụng, thử fallback.", model);
                }
            }

            return null;
        }
    }
}
