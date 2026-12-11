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

        public virtual Task<GeminiCallResult> CallGeminiAsync(
            string systemPrompt,
            JsonArray contents,
            JsonArray tools,
            string traceId,
            CancellationToken ct)
            => CallGeminiAsync(systemPrompt, contents, tools, traceId, ct, null, null, null);

        public virtual async Task<GeminiCallResult> CallGeminiAsync(
            string systemPrompt,
            JsonArray contents,
            JsonArray tools,
            string traceId,
            CancellationToken ct,
            int? thinkingBudgetOverride,
            int? attemptTimeoutOverrideSeconds,
            int? maxRetriesOverride)
        {
            if (string.IsNullOrWhiteSpace(_options.ApiKey) && _openAiFallback?.IsConfigured == true)
            {
                _logger.LogInformation("[AgentTrace:{TraceId}] fallback_triggered provider=openai reason=gemini_unconfigured", traceId);
                return await _openAiFallback.CallAsync(systemPrompt, contents, tools, traceId, ct);
            }
            var modelsToTry = new List<string> { _options.Model };
            if (_options.FallbackModels != null)
            {
                foreach (var fb in _options.FallbackModels)
                {
                    if (!string.IsNullOrWhiteSpace(fb) && !modelsToTry.Contains(fb, StringComparer.OrdinalIgnoreCase))
                        modelsToTry.Add(fb.Trim());
                }
            }

            int maxRetries = Math.Clamp(maxRetriesOverride ?? _options.MaxRetriesPerModel, 0, 4);
            int attemptTimeoutSec = Math.Clamp(attemptTimeoutOverrideSeconds ?? _options.AttemptTimeoutSeconds, 5, 60);
            int lastStatus = 0;
            string? lastUserError = null;
            long totalLatencyMs = 0;

            foreach (var model in modelsToTry)
            {
                var generationConfig = new JsonObject
                {
                    ["temperature"] = 0.3,
                    ["maxOutputTokens"] = 4096
                };

                // Gemini 2.5 Flash tính thinking tokens vào chung maxOutputTokens.
                // Với RAG Q&A (tài liệu đã nằm sẵn trong prompt), truyền thinkingBudgetOverride=0 giúp phản hồi nhanh 1.5-3s (thay vì 10-25s).
                // Với AI Agent (gọi tool nhiều bước), giữ mặc định thinkingBudget=1024.
                if (model.StartsWith("gemini-2.5-flash", StringComparison.OrdinalIgnoreCase) &&
                    !model.Contains("lite", StringComparison.OrdinalIgnoreCase))
                {
                    generationConfig["thinkingConfig"] = new JsonObject
                    {
                        ["thinkingBudget"] = Math.Clamp(thinkingBudgetOverride ?? 1024, 0, 4096)
                    };
                }

                var payloadJson = new JsonObject
                {
                    ["systemInstruction"] = new JsonObject
                    {
                        ["parts"] = new JsonArray { new JsonObject { ["text"] = systemPrompt } }
                    },
                    ["contents"] = contents.DeepClone(),
                    ["tools"] = tools.DeepClone(),
                    ["generationConfig"] = generationConfig
                }.ToJsonString();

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

                        // Nếu gặp lỗi 404 (model không tồn tại/ngừng hỗ trợ) hoặc 400 -> bỏ retry model này, nhảy ngay sang model fallback (vd: gemini-2.5-flash-lite)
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

        /// <summary>
        /// Gọi Gemini qua endpoint SSE (:streamGenerateContent?alt=sse) cho RAG Chat để đẩy từng mẩu chữ về UI ngay lập tức.
        /// Không tốn thêm bất kỳ token nào so với generateContent thông thường; tự động fallback sang OpenAI nếu Gemini lỗi.
        /// </summary>
        public virtual async Task<(GeminiCallResult Result, string FullText)> StreamGeminiTextAsync(
            string systemPrompt,
            JsonArray contents,
            string traceId,
            Func<string, Task> onDelta,
            CancellationToken ct,
            int thinkingBudget = 0,
            int attemptTimeoutSeconds = 18)
        {
            if (string.IsNullOrWhiteSpace(_options.ApiKey) && _openAiFallback?.IsConfigured == true)
            {
                var fb = await _openAiFallback.CallAsync(systemPrompt, contents, new JsonArray(), traceId, ct);
                var fbText = ExtractPlainText(fb.Payload);
                if (!string.IsNullOrEmpty(fbText))
                {
                    await onDelta(fbText);
                }
                return (fb, fbText);
            }

            var modelsToTry = new List<string> { _options.Model };
            if (_options.FallbackModels != null)
            {
                foreach (var fb in _options.FallbackModels)
                {
                    if (!string.IsNullOrWhiteSpace(fb) && !modelsToTry.Contains(fb, StringComparer.OrdinalIgnoreCase))
                    {
                        modelsToTry.Add(fb.Trim());
                    }
                }
            }

            int lastStatus = 0;
            string? lastUserError = null;
            long totalLatencyMs = 0;

            foreach (var model in modelsToTry)
            {
                var generationConfig = new JsonObject
                {
                    ["temperature"] = 0.3,
                    ["maxOutputTokens"] = 4096
                };

                if (model.StartsWith("gemini-2.5-flash", StringComparison.OrdinalIgnoreCase) &&
                    !model.Contains("lite", StringComparison.OrdinalIgnoreCase))
                {
                    generationConfig["thinkingConfig"] = new JsonObject
                    {
                        ["thinkingBudget"] = Math.Clamp(thinkingBudget, 0, 4096)
                    };
                }

                var payloadJson = new JsonObject
                {
                    ["systemInstruction"] = new JsonObject
                    {
                        ["parts"] = new JsonArray { new JsonObject { ["text"] = systemPrompt } }
                    },
                    ["contents"] = contents.DeepClone(),
                    ["generationConfig"] = generationConfig
                }.ToJsonString();

                var sw = Stopwatch.StartNew();
                var url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:streamGenerateContent?alt=sse";
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(payloadJson, Encoding.UTF8, "application/json")
                };
                req.Headers.Add("x-goog-api-key", _options.ApiKey);

                using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                attemptCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(attemptTimeoutSeconds, 6, 45)));

                var fullBuilder = new StringBuilder();
                int promptTokens = 0;
                int outputTokens = 0;

                try
                {
                    using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, attemptCts.Token);
                    lastStatus = (int)res.StatusCode;

                    if (!res.IsSuccessStatusCode)
                    {
                        var errBody = await res.Content.ReadAsStringAsync(ct);
                        sw.Stop();
                        totalLatencyMs += sw.ElapsedMilliseconds;
                        lastUserError = MapStatusToUserError(lastStatus);
                        _logger.LogWarning(
                            "[AgentTrace:{TraceId}] stream_failed model={Model} status={Status} body={Body}",
                            traceId, model, lastStatus, errBody.Length > 250 ? errBody[..250] : errBody);
                        continue;
                    }

                    await using var stream = await res.Content.ReadAsStreamAsync(attemptCts.Token);
                    using var reader = new System.IO.StreamReader(stream, Encoding.UTF8);

                    string? line;
                    while ((line = await reader.ReadLineAsync(attemptCts.Token)) != null)
                    {
                        if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;

                        var jsonSlice = line[5..].Trim();
                        if (jsonSlice.Length == 0 || jsonSlice == "[DONE]") continue;

                        JsonNode? chunkNode;
                        try
                        {
                            chunkNode = JsonNode.Parse(jsonSlice);
                        }
                        catch
                        {
                            continue;
                        }

                        var usage = chunkNode?["usageMetadata"];
                        if (usage != null)
                        {
                            promptTokens = usage["promptTokenCount"]?.GetValue<int>() ?? promptTokens;
                            outputTokens = usage["candidatesTokenCount"]?.GetValue<int>() ?? outputTokens;
                        }

                        var delta = ExtractPlainText(chunkNode);
                        if (!string.IsNullOrEmpty(delta))
                        {
                            fullBuilder.Append(delta);
                            await onDelta(delta);
                        }
                    }

                    sw.Stop();
                    totalLatencyMs += sw.ElapsedMilliseconds;
                    var finalText = fullBuilder.ToString();
                    return (
                        new GeminiCallResult(true, null, 200, null, model, totalLatencyMs, promptTokens, outputTokens),
                        finalText);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    sw.Stop();
                    totalLatencyMs += sw.ElapsedMilliseconds;
                    lastStatus = 504;
                    lastUserError = "Kết nối streaming tới Gemini AI bị quá thời gian chờ.";
                    if (fullBuilder.Length > 0)
                    {
                        return (
                            new GeminiCallResult(true, null, 200, null, model, totalLatencyMs, promptTokens, outputTokens),
                            fullBuilder.ToString());
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    sw.Stop();
                    totalLatencyMs += sw.ElapsedMilliseconds;
                    lastStatus = 503;
                    lastUserError = "Không thể kết nối streaming tới máy chủ Gemini AI.";
                    _logger.LogWarning(ex, "[AgentTrace:{TraceId}] stream_error model={Model}", traceId, model);
                }
            }

            if (_openAiFallback?.IsConfigured == true)
            {
                var fbRes = await _openAiFallback.CallAsync(systemPrompt, contents, new JsonArray(), traceId, ct);
                var fbText = ExtractPlainText(fbRes.Payload);
                if (!string.IsNullOrEmpty(fbText))
                {
                    await onDelta(fbText);
                }
                return (fbRes with { LatencyMs = totalLatencyMs + fbRes.LatencyMs }, fbText);
            }

            return (
                new GeminiCallResult(false, null, lastStatus, lastUserError ?? "Không nhận được phản hồi từ Gemini API.", modelsToTry[^1], totalLatencyMs, 0, 0),
                string.Empty);
        }

        private static string ExtractPlainText(JsonNode? root)
        {
            var parts = root?["candidates"]?[0]?["content"]?["parts"]?.AsArray();
            if (parts == null || parts.Count == 0) return string.Empty;

            var sb = new StringBuilder();
            foreach (var p in parts)
            {
                if (p?["thought"]?.GetValue<bool>() == true) continue;
                var t = p?["text"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(t)) sb.Append(t);
            }
            return sb.ToString();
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
        /// Model embedding DUY NHẤT cho Hybrid RAG. Mọi vector trong kho phải cùng model + cùng số chiều
        /// thì phép so khớp cosine mới có nghĩa; đổi một trong hai giá trị này sẽ khiến background sync tự nhúng lại toàn kho.
        /// </summary>
        public const string EmbeddingModel = "gemini-embedding-001";
        public const int EmbeddingDimensions = 768;
        public const string TaskRetrievalQuery = "RETRIEVAL_QUERY";
        public const string TaskRetrievalDocument = "RETRIEVAL_DOCUMENT";

        /// <summary>Định danh phiên bản embedding được lưu kèm từng chunk (vd: "gemini-embedding-001@768").</summary>
        public static string EmbeddingModelId => $"{EmbeddingModel}@{EmbeddingDimensions}";

        public bool IsEmbeddingConfigured => !string.IsNullOrWhiteSpace(_options.ApiKey);

        /// <summary>
        /// Tạo vector embedding cho câu hỏi (taskType=RETRIEVAL_QUERY). Trả về null nếu chưa cấu hình hoặc API lỗi
        /// để pipeline rơi về tìm kiếm từ khóa (KHÔNG đổi sang provider khác vì khác không gian vector).
        /// </summary>
        public virtual async Task<float[]?> TryGetEmbeddingAsync(
            string text,
            CancellationToken ct = default,
            string taskType = TaskRetrievalQuery)
        {
            if (!IsEmbeddingConfigured || string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var payload = BuildEmbedRequest(text, taskType, includeModel: false).ToJsonString();

            try
            {
                var url = $"https://generativelanguage.googleapis.com/v1beta/models/{EmbeddingModel}:embedContent";
                using var req = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                req.Headers.Add("x-goog-api-key", _options.ApiKey);

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(4));

                using var res = await _http.SendAsync(req, timeoutCts.Token);
                if ((int)res.StatusCode is 401 or 403)
                {
                    _logger.LogWarning("[Gemini Embedding] API Key không hợp lệ hoặc bị từ chối ({Status}).", (int)res.StatusCode);
                    return null;
                }
                if (!res.IsSuccessStatusCode)
                {
                    _logger.LogDebug("[Gemini Embedding] HTTP {Status}", (int)res.StatusCode);
                    return null;
                }

                var body = await res.Content.ReadAsStringAsync(ct);
                return ParseVector(JsonNode.Parse(body)?["embedding"]?["values"]?.AsArray());
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _logger.LogDebug(ex, "[Gemini Embedding] Không thể tạo embedding.");
                return null;
            }
        }

        /// <summary>
        /// Tạo vector embedding theo lô (tối đa 50 đoạn / HTTP request) qua :batchEmbedContents (taskType=RETRIEVAL_DOCUMENT).
        /// </summary>
        public virtual async Task<(List<float[]?> Vectors, int LastStatusCode)> TryBatchGetEmbeddingsAsync(
            IReadOnlyList<string> texts,
            CancellationToken ct = default,
            string taskType = TaskRetrievalDocument)
        {
            var results = new List<float[]?>(texts.Count);
            for (int i = 0; i < texts.Count; i++) results.Add(null);

            if (!IsEmbeddingConfigured || texts.Count == 0)
            {
                return (results, 0);
            }

            const int batchSize = 50;
            int lastStatus = 200;

            for (int offset = 0; offset < texts.Count; offset += batchSize)
            {
                int count = Math.Min(batchSize, texts.Count - offset);
                bool batchSucceeded = false;

                try
                {
                    var requestsArray = new JsonArray();
                    for (int i = 0; i < count; i++)
                    {
                        requestsArray.Add(BuildEmbedRequest(texts[offset + i] ?? string.Empty, taskType, includeModel: true));
                    }

                    var payload = new JsonObject { ["requests"] = requestsArray }.ToJsonString();
                    var url = $"https://generativelanguage.googleapis.com/v1beta/models/{EmbeddingModel}:batchEmbedContents";
                    using var req = new HttpRequestMessage(HttpMethod.Post, url)
                    {
                        Content = new StringContent(payload, Encoding.UTF8, "application/json")
                    };
                    req.Headers.Add("x-goog-api-key", _options.ApiKey);

                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeoutCts.CancelAfter(TimeSpan.FromSeconds(20));

                    using var res = await _http.SendAsync(req, timeoutCts.Token);
                    lastStatus = (int)res.StatusCode;

                    if (lastStatus is 401 or 403 or 429)
                    {
                        return (results, lastStatus);
                    }

                    if (res.IsSuccessStatusCode)
                    {
                        var body = await res.Content.ReadAsStringAsync(ct);
                        var embeddings = JsonNode.Parse(body)?["embeddings"]?.AsArray();
                        if (embeddings != null && embeddings.Count == count)
                        {
                            for (int i = 0; i < count; i++)
                            {
                                results[offset + i] = ParseVector(embeddings[i]?["values"]?.AsArray());
                            }
                            batchSucceeded = true;
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "[Gemini BatchEmbedding] Lô embedding lỗi, thử từng đoạn.");
                }

                if (!batchSucceeded)
                {
                    // Fallback nhẹ từng đoạn nếu endpoint batch gặp sự cố cục bộ (vẫn cùng model + taskType)
                    for (int i = 0; i < count; i++)
                    {
                        results[offset + i] = await TryGetEmbeddingAsync(texts[offset + i], ct, taskType);
                    }
                }
            }

            return (results, lastStatus);
        }

        private static JsonObject BuildEmbedRequest(string text, string taskType, bool includeModel)
        {
            var trimmed = text.Length > 6000 ? text[..6000] : text;
            var obj = new JsonObject();
            if (includeModel)
            {
                obj["model"] = $"models/{EmbeddingModel}";
            }
            obj["content"] = new JsonObject
            {
                ["parts"] = new JsonArray { new JsonObject { ["text"] = trimmed } }
            };
            obj["taskType"] = taskType;
            obj["outputDimensionality"] = EmbeddingDimensions;
            return obj;
        }

        /// <summary>
        /// Chỉ chấp nhận vector đúng số chiều cấu hình — chặn từ gốc lỗi trộn vector khác chiều trong kho.
        /// </summary>
        private static float[]? ParseVector(JsonArray? values)
        {
            if (values == null || values.Count != EmbeddingDimensions) return null;

            var vector = new float[values.Count];
            for (int i = 0; i < values.Count; i++)
            {
                vector[i] = values[i]?.GetValue<float>() ?? 0f;
            }
            return vector;
        }
    }
}
