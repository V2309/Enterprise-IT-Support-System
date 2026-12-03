using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskPilot.Server.Services.Agent
{
    /// <summary>
    /// Fallback transport to OpenAI Chat Completions (/v1/chat/completions)
    /// when Gemini API is unavailable (503/429/timeout) or unconfigured.
    /// Translates Gemini contents/tools/functionCalls transparently into GeminiCallResult.
    /// </summary>
    public class OpenAiFallbackClient
    {
        private readonly HttpClient _http;
        private readonly OpenAiOptions _options;
        private readonly ILogger<OpenAiFallbackClient> _logger;

        public OpenAiFallbackClient(
            HttpClient http,
            IOptions<OpenAiOptions> options,
            ILogger<OpenAiFallbackClient> logger)
        {
            _http = http;
            _options = options.Value;
            _logger = logger;
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.ApiKey);

        public virtual async Task<GeminiCallResult> CallAsync(
            string systemPrompt,
            JsonArray contents,
            JsonArray tools,
            string traceId,
            CancellationToken ct)
        {
            var modelLabel = $"openai:{_options.Model}";
            if (!IsConfigured)
            {
                return new GeminiCallResult(false, null, 503, "Chưa cấu hình OpenAI fallback.", modelLabel, 0, 0, 0);
            }

            var payload = BuildOpenAiPayload(systemPrompt, contents, tools, _options.Model);
            var sw = Stopwatch.StartNew();

            using var req = new HttpRequestMessage(HttpMethod.Post, _options.BaseUrl)
            {
                Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

            int timeoutSec = Math.Clamp(_options.TimeoutSeconds, 5, 60);
            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attemptCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

            try
            {
                using var res = await _http.SendAsync(req, attemptCts.Token);
                var body = await res.Content.ReadAsStringAsync(ct);
                sw.Stop();
                int status = (int)res.StatusCode;

                if (!res.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "[AgentTrace:{TraceId}] fallback_provider=openai model={Model} status={Status} latency_ms={Latency} body={Body}",
                        traceId, _options.Model, status, sw.ElapsedMilliseconds, body.Length > 300 ? body[..300] : body);
                    return new GeminiCallResult(
                        false,
                        null,
                        status,
                        $"Gemini quá tải và OpenAI fallback cũng trả lỗi (HTTP {status}).",
                        modelLabel,
                        sw.ElapsedMilliseconds,
                        0,
                        0);
                }

                var parsed = JsonNode.Parse(body);
                var geminiPayload = ConvertOpenAiResponseToGemini(parsed);
                var usage = parsed?["usage"];
                int promptTokens = usage?["prompt_tokens"]?.GetValue<int>() ?? 0;
                int outputTokens = usage?["completion_tokens"]?.GetValue<int>() ?? 0;

                _logger.LogInformation(
                    "[AgentTrace:{TraceId}] fallback_provider=openai model={Model} status=200 latency_ms={Latency} prompt_tokens={PromptTokens} output_tokens={OutputTokens}",
                    traceId, _options.Model, sw.ElapsedMilliseconds, promptTokens, outputTokens);

                return new GeminiCallResult(true, geminiPayload, 200, null, modelLabel, sw.ElapsedMilliseconds, promptTokens, outputTokens);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                sw.Stop();
                _logger.LogWarning("[AgentTrace:{TraceId}] fallback_timeout provider=openai model={Model} after_ms={Latency}",
                    traceId, _options.Model, sw.ElapsedMilliseconds);
                return new GeminiCallResult(false, null, 504, "OpenAI fallback bị quá thời gian chờ (Timeout).", modelLabel, sw.ElapsedMilliseconds, 0, 0);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                sw.Stop();
                _logger.LogWarning(ex, "[AgentTrace:{TraceId}] fallback_error provider=openai model={Model}", traceId, _options.Model);
                return new GeminiCallResult(false, null, 503, "Không thể kết nối tới OpenAI fallback.", modelLabel, sw.ElapsedMilliseconds, 0, 0);
            }
        }

        /// <summary>
        /// Tạo vector embedding bằng OpenAI (text-embedding-3-small) cho Hybrid RAG.
        /// </summary>
        public virtual async Task<float[]?> TryGetEmbeddingAsync(string text, CancellationToken ct = default)
        {
            if (!IsConfigured || string.IsNullOrWhiteSpace(text)) return null;

            var trimmed = text.Length > 6000 ? text[..6000] : text;
            var embeddingsUrl = ResolveEmbeddingsUrl(_options.BaseUrl);
            var payload = new JsonObject
            {
                ["model"] = "text-embedding-3-small",
                ["input"] = trimmed
            }.ToJsonString();

            using var req = new HttpRequestMessage(HttpMethod.Post, embeddingsUrl)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

            try
            {
                using var res = await _http.SendAsync(req, timeoutCts.Token);
                if (!res.IsSuccessStatusCode)
                {
                    _logger.LogWarning("[OpenAI Embedding] HTTP {Status}", (int)res.StatusCode);
                    return null;
                }

                var body = await res.Content.ReadAsStringAsync(ct);
                var parsed = JsonNode.Parse(body);
                var values = parsed?["data"]?[0]?["embedding"]?.AsArray();
                if (values == null || values.Count == 0) return null;

                var vector = new float[values.Count];
                for (int i = 0; i < values.Count; i++)
                {
                    vector[i] = values[i]?.GetValue<float>() ?? 0f;
                }
                return vector;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[OpenAI Embedding] Không thể tạo embedding.");
                return null;
            }
        }

        private static string ResolveEmbeddingsUrl(string chatCompletionsUrl)
        {
            if (string.IsNullOrWhiteSpace(chatCompletionsUrl))
            {
                return "https://api.openai.com/v1/embeddings";
            }

            const string suffix = "/chat/completions";
            if (chatCompletionsUrl.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                return chatCompletionsUrl[..^suffix.Length] + "/embeddings";
            }

            return "https://api.openai.com/v1/embeddings";
        }

        public static JsonObject BuildOpenAiPayload(string systemPrompt, JsonArray contents, JsonArray tools, string model)
        {
            var messages = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "system",
                    ["content"] = systemPrompt
                }
            };

            var pendingCallIds = new Queue<(string Name, string Id)>();
            int callSeq = 0;

            foreach (var item in contents)
            {
                if (item is not JsonObject msgObj) continue;
                var role = msgObj["role"]?.GetValue<string>() == "model" ? "assistant" : "user";
                var parts = msgObj["parts"]?.AsArray();
                if (parts == null || parts.Count == 0) continue;

                var functionCalls = parts.Where(p => p?["functionCall"] != null).ToList();
                if (functionCalls.Count > 0)
                {
                    var toolCalls = new JsonArray();
                    foreach (var fcNode in functionCalls)
                    {
                        var fc = fcNode!["functionCall"]!;
                        var fnName = fc["name"]?.GetValue<string>() ?? string.Empty;
                        var argsJson = fc["args"]?.ToJsonString() ?? "{}";
                        var callId = $"call_{++callSeq}";
                        pendingCallIds.Enqueue((fnName, callId));

                        toolCalls.Add(new JsonObject
                        {
                            ["id"] = callId,
                            ["type"] = "function",
                            ["function"] = new JsonObject
                            {
                                ["name"] = fnName,
                                ["arguments"] = argsJson
                            }
                        });
                    }

                    messages.Add(new JsonObject
                    {
                        ["role"] = "assistant",
                        ["content"] = null,
                        ["tool_calls"] = toolCalls
                    });
                    continue;
                }

                var functionResponses = parts.Where(p => p?["functionResponse"] != null).ToList();
                if (functionResponses.Count > 0)
                {
                    foreach (var frNode in functionResponses)
                    {
                        var fr = frNode!["functionResponse"]!;
                        var fnName = fr["name"]?.GetValue<string>() ?? string.Empty;
                        var respJson = fr["response"]?.ToJsonString() ?? "{}";

                        string callId = pendingCallIds.Count > 0
                            ? pendingCallIds.Dequeue().Id
                            : $"call_{fnName}_{++callSeq}";

                        messages.Add(new JsonObject
                        {
                            ["role"] = "tool",
                            ["tool_call_id"] = callId,
                            ["content"] = respJson
                        });
                    }
                    continue;
                }

                bool hasImage = parts.Any(p => p?["inlineData"] != null);
                if (!hasImage)
                {
                    var text = string.Join("\n", parts
                        .Select(p => p?["text"]?.GetValue<string>())
                        .Where(t => !string.IsNullOrWhiteSpace(t)));

                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        messages.Add(new JsonObject
                        {
                            ["role"] = role,
                            ["content"] = text
                        });
                    }
                }
                else
                {
                    var contentParts = new JsonArray();
                    foreach (var part in parts)
                    {
                        var txt = part?["text"]?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(txt))
                        {
                            contentParts.Add(new JsonObject
                            {
                                ["type"] = "text",
                                ["text"] = txt
                            });
                        }

                        var inlineData = part?["inlineData"];
                        if (inlineData != null)
                        {
                            var mime = inlineData["mime_type"]?.GetValue<string>() ?? "image/png";
                            var data = inlineData["data"]?.GetValue<string>() ?? string.Empty;
                            if (!string.IsNullOrEmpty(data))
                            {
                                contentParts.Add(new JsonObject
                                {
                                    ["type"] = "image_url",
                                    ["image_url"] = new JsonObject
                                    {
                                        ["url"] = $"data:{mime};base64,{data}"
                                    }
                                });
                            }
                        }
                    }

                    if (contentParts.Count > 0)
                    {
                        messages.Add(new JsonObject
                        {
                            ["role"] = role,
                            ["content"] = contentParts
                        });
                    }
                }
            }

            var payload = new JsonObject
            {
                ["model"] = model,
                ["messages"] = messages,
                ["temperature"] = 0.3,
                ["max_tokens"] = 1024
            };

            var openAiTools = ConvertGeminiToolsToOpenAi(tools);
            if (openAiTools.Count > 0)
            {
                payload["tools"] = openAiTools;
            }

            return payload;
        }

        private static JsonArray ConvertGeminiToolsToOpenAi(JsonArray tools)
        {
            var result = new JsonArray();
            foreach (var toolBlock in tools)
            {
                var declarations = toolBlock?["functionDeclarations"]?.AsArray();
                if (declarations == null) continue;

                foreach (var declNode in declarations)
                {
                    if (declNode is not JsonObject decl) continue;
                    var name = decl["name"]?.GetValue<string>();
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    var description = decl["description"]?.GetValue<string>() ?? string.Empty;
                    var parameters = decl["parameters"] != null
                        ? NormalizeSchemaTypes(decl["parameters"]!.DeepClone())
                        : new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };

                    result.Add(new JsonObject
                    {
                        ["type"] = "function",
                        ["function"] = new JsonObject
                        {
                            ["name"] = name,
                            ["description"] = description,
                            ["parameters"] = parameters
                        }
                    });
                }
            }
            return result;
        }

        private static JsonNode NormalizeSchemaTypes(JsonNode node)
        {
            if (node is JsonObject obj)
            {
                if (obj["type"] is JsonValue tv && tv.TryGetValue<string>(out var typeStr))
                {
                    obj["type"] = typeStr.ToLowerInvariant();
                }

                foreach (var kvp in obj.ToList())
                {
                    if (kvp.Value != null)
                    {
                        NormalizeSchemaTypes(kvp.Value);
                    }
                }
            }
            else if (node is JsonArray arr)
            {
                foreach (var item in arr)
                {
                    if (item != null) NormalizeSchemaTypes(item);
                }
            }

            return node;
        }

        public static JsonObject ConvertOpenAiResponseToGemini(JsonNode? openAiResponse)
        {
            var parts = new JsonArray();
            var message = openAiResponse?["choices"]?[0]?["message"];
            var toolCalls = message?["tool_calls"]?.AsArray();

            if (toolCalls != null && toolCalls.Count > 0)
            {
                foreach (var tc in toolCalls)
                {
                    var fn = tc?["function"];
                    var name = fn?["name"]?.GetValue<string>() ?? string.Empty;
                    var argsRaw = fn?["arguments"]?.GetValue<string>();
                    JsonNode argsNode;
                    try
                    {
                        argsNode = !string.IsNullOrWhiteSpace(argsRaw)
                            ? (JsonNode.Parse(argsRaw) ?? new JsonObject())
                            : new JsonObject();
                    }
                    catch
                    {
                        argsNode = new JsonObject();
                    }

                    parts.Add(new JsonObject
                    {
                        ["functionCall"] = new JsonObject
                        {
                            ["name"] = name,
                            ["args"] = argsNode
                        }
                    });
                }
            }
            else
            {
                var text = message?["content"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    parts.Add(new JsonObject { ["text"] = text });
                }
            }

            return new JsonObject
            {
                ["candidates"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["content"] = new JsonObject
                        {
                            ["role"] = "model",
                            ["parts"] = parts
                        }
                    }
                }
            };
        }
    }
}
