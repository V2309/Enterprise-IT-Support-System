using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services.Agent
{
    public record GeminiLoopResult(
        bool IsSuccess,
        string? Text,
        string? ErrorMessage = null,
        bool MaxTurnsReached = false,
        string TraceId = "",
        int TotalPromptTokens = 0,
        int TotalOutputTokens = 0,
        long TotalLatencyMs = 0,
        int ToolCallsCount = 0,
        string ModelUsed = "");

    /// <summary>
    /// Bounded multi-turn function-calling loop with duration budget, repeated-failure stop rule,
    /// structured trace logging, and JSON schema helpers.
    /// </summary>
    public static class GeminiToolLoop
    {
        public static async Task<GeminiLoopResult> RunAsync(
            GeminiHttpClient client,
            string agentName,
            string systemPrompt,
            JsonArray contents,
            JsonArray tools,
            int maxTurns,
            Func<string, JsonObject, CancellationToken, Task<JsonNode>> toolExecutor,
            ILogger? logger = null,
            int maxDurationSeconds = 45,
            int maxRepeatedFailures = 2,
            CancellationToken ct = default,
            int maxTotalTokens = 12000)
        {
            var traceId = Guid.NewGuid().ToString("N")[..12];
            var loopSw = Stopwatch.StartNew();
            int totalPromptTokens = 0;
            int totalOutputTokens = 0;
            int repeatedFailures = 0;
            int toolCallsCount = 0;
            string lastModelUsed = string.Empty;

            logger?.LogInformation("[AgentTrace:{TraceId}] run_started agent={Agent} max_turns={MaxTurns}",
                traceId, agentName, maxTurns);

            for (int turn = 0; turn < maxTurns; turn++)
            {
                if (loopSw.Elapsed.TotalSeconds >= maxDurationSeconds)
                {
                    logger?.LogWarning("[AgentTrace:{TraceId}] run_failed reason=budget_duration_exceeded elapsed_ms={Elapsed}",
                        traceId, loopSw.ElapsedMilliseconds);
                    return new GeminiLoopResult(false, null, "Quá thời gian xử lý cho phép của AI Agent.", false, traceId, totalPromptTokens, totalOutputTokens, loopSw.ElapsedMilliseconds, toolCallsCount, lastModelUsed);
                }

                if (maxTotalTokens > 0 && (totalPromptTokens + totalOutputTokens) >= maxTotalTokens)
                {
                    logger?.LogWarning("[AgentTrace:{TraceId}] run_failed reason=budget_tokens_exceeded tokens={Tokens}",
                        traceId, totalPromptTokens + totalOutputTokens);
                    return new GeminiLoopResult(false, null, "Đã vượt ngân sách token cho một lượt xử lý AI.", false, traceId, totalPromptTokens, totalOutputTokens, loopSw.ElapsedMilliseconds, toolCallsCount, lastModelUsed);
                }

                var callResult = await client.CallGeminiAsync(systemPrompt, contents, tools, traceId, ct);
                totalPromptTokens += callResult.PromptTokens;
                totalOutputTokens += callResult.OutputTokens;
                if (!string.IsNullOrWhiteSpace(callResult.ModelUsed))
                {
                    lastModelUsed = callResult.ModelUsed;
                }

                if (!callResult.IsSuccess || callResult.Payload == null)
                {
                    logger?.LogWarning("[AgentTrace:{TraceId}] run_failed reason=model_error status={Status}",
                        traceId, callResult.StatusCode);
                    return new GeminiLoopResult(
                        false,
                        null,
                        callResult.UserError ?? "Không nhận được phản hồi từ Gemini API.",
                        false,
                        traceId,
                        totalPromptTokens,
                        totalOutputTokens,
                        loopSw.ElapsedMilliseconds,
                        toolCallsCount,
                        lastModelUsed);
                }

                var content = callResult.Payload["candidates"]?[0]?["content"];
                var parts = content?["parts"]?.AsArray();
                if (parts == null || parts.Count == 0)
                {
                    logger?.LogWarning("[AgentTrace:{TraceId}] run_failed reason=empty_parts", traceId);
                    return new GeminiLoopResult(false, null, "Phản hồi AI rỗng.", false, traceId, totalPromptTokens, totalOutputTokens, loopSw.ElapsedMilliseconds, toolCallsCount, lastModelUsed);
                }

                var fnCalls = parts.Where(p => p?["functionCall"] != null).ToList();
                if (fnCalls.Count == 0)
                {
                    var finalText = string.Join("\n", parts
                        .Where(p => p?["thought"]?.GetValue<bool>() != true)
                        .Select(p => p?["text"]?.GetValue<string>())
                        .Where(t => !string.IsNullOrWhiteSpace(t)));

                    if (string.IsNullOrWhiteSpace(finalText))
                    {
                        return new GeminiLoopResult(false, null, "Phản hồi AI rỗng.", false, traceId, totalPromptTokens, totalOutputTokens, loopSw.ElapsedMilliseconds, toolCallsCount, lastModelUsed);
                    }

                    logger?.LogInformation(
                        "[AgentTrace:{TraceId}] run_completed agent={Agent} turns={Turns} latency_ms={Latency} prompt_tokens={PromptTokens} output_tokens={OutputTokens}",
                        traceId, agentName, turn + 1, loopSw.ElapsedMilliseconds, totalPromptTokens, totalOutputTokens);

                    return new GeminiLoopResult(true, finalText.Trim(), null, false, traceId, totalPromptTokens, totalOutputTokens, loopSw.ElapsedMilliseconds, toolCallsCount, lastModelUsed);
                }

                contents.Add(content!.DeepClone());
                var responseParts = new JsonArray();

                foreach (var callNode in fnCalls)
                {
                    toolCallsCount++;
                    var fnCall = callNode!["functionCall"]!;
                    var fnName = fnCall["name"]?.GetValue<string>() ?? string.Empty;
                    var args = fnCall["args"]?.AsObject() ?? new JsonObject();

                    logger?.LogInformation("[AgentTrace:{TraceId}] tool_requested tool={Tool}", traceId, fnName);

                    JsonNode resultNode;
                    bool toolErrored = false;
                    try
                    {
                        resultNode = await toolExecutor(fnName, args, ct);
                        if (resultNode is JsonObject obj && obj["error"] != null)
                        {
                            toolErrored = true;
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        toolErrored = true;
                        resultNode = new JsonObject { ["error"] = ex.Message };
                        logger?.LogWarning(ex, "[AgentTrace:{TraceId}] tool_failed tool={Tool}", traceId, fnName);
                    }

                    if (toolErrored) repeatedFailures++;
                    else repeatedFailures = 0;

                    logger?.LogInformation("[AgentTrace:{TraceId}] tool_completed tool={Tool} errored={Errored}",
                        traceId, fnName, toolErrored);

                    responseParts.Add(new JsonObject
                    {
                        ["functionResponse"] = new JsonObject
                        {
                            ["name"] = fnName,
                            ["response"] = resultNode
                        }
                    });
                }

                if (repeatedFailures >= maxRepeatedFailures)
                {
                    logger?.LogWarning("[AgentTrace:{TraceId}] run_failed reason=repeated_tool_failures count={Count}",
                        traceId, repeatedFailures);
                    return new GeminiLoopResult(
                        false,
                        null,
                        "AI Agent dừng lại do công cụ gặp lỗi liên tiếp. Vui lòng thử lại hoặc thao tác thủ công.",
                        false,
                        traceId,
                        totalPromptTokens,
                        totalOutputTokens,
                        loopSw.ElapsedMilliseconds,
                        toolCallsCount,
                        lastModelUsed);
                }

                contents.Add(new JsonObject
                {
                    ["role"] = "user",
                    ["parts"] = responseParts
                });
            }

            logger?.LogWarning("[AgentTrace:{TraceId}] run_completed max_turns_reached=true latency_ms={Latency}",
                traceId, loopSw.ElapsedMilliseconds);
            return new GeminiLoopResult(true, null, null, MaxTurnsReached: true, traceId, totalPromptTokens, totalOutputTokens, loopSw.ElapsedMilliseconds, toolCallsCount, lastModelUsed);
        }

        public static JsonObject BuildToolSchema(
            string name,
            string description,
            JsonObject properties,
            string[]? required = null)
        {
            var schema = new JsonObject
            {
                ["name"] = name,
                ["description"] = description,
                ["parameters"] = new JsonObject
                {
                    ["type"] = "OBJECT",
                    ["properties"] = properties
                }
            };

            if (required != null && required.Length > 0)
            {
                var reqArr = new JsonArray();
                foreach (var r in required) reqArr.Add(r);
                schema["parameters"]!["required"] = reqArr;
            }

            return schema;
        }

        public static int TryGetInt(JsonNode? node, int defaultValue)
        {
            if (node is not JsonValue val) return defaultValue;

            if (val.TryGetValue<int>(out var i)) return i;
            if (val.TryGetValue<double>(out var d)) return (int)Math.Round(d);
            if (val.TryGetValue<string>(out var s) && int.TryParse(s, out var parsed)) return parsed;

            return defaultValue;
        }
    }
}
