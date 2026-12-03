using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Services.Agent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DeskPilot.Tests;

public class GeminiToolLoopTests
{
    private sealed class FakeGeminiHttpClient : GeminiHttpClient
    {
        private readonly Queue<GeminiCallResult> _responses;

        public int CallCount { get; private set; }

        public FakeGeminiHttpClient(IEnumerable<GeminiCallResult> responses)
            : base(
                new HttpClient(),
                Options.Create(new GeminiOptions { ApiKey = "test-key", Model = "gemini-test" }),
                NullLogger<GeminiHttpClient>.Instance)
        {
            _responses = new Queue<GeminiCallResult>(responses);
        }

        public override Task<GeminiCallResult> CallGeminiAsync(
            string systemPrompt,
            JsonArray contents,
            JsonArray tools,
            string traceId,
            CancellationToken ct)
        {
            CallCount++;
            if (_responses.Count == 0)
            {
                return Task.FromResult(new GeminiCallResult(
                    false, null, 500, "No fake response left", "gemini-test", 1, 0, 0));
            }
            return Task.FromResult(_responses.Dequeue());
        }
    }

    private static GeminiCallResult TextResult(string text, int promptTokens = 10, int outputTokens = 5)
    {
        var payload = new JsonObject
        {
            ["candidates"] = new JsonArray
            {
                new JsonObject
                {
                    ["content"] = new JsonObject
                    {
                        ["role"] = "model",
                        ["parts"] = new JsonArray { new JsonObject { ["text"] = text } }
                    }
                }
            }
        };
        return new GeminiCallResult(true, payload, 200, null, "gemini-test", 12, promptTokens, outputTokens);
    }

    private static GeminiCallResult FunctionCallResult(string name, JsonObject args, int promptTokens = 15, int outputTokens = 8)
    {
        var payload = new JsonObject
        {
            ["candidates"] = new JsonArray
            {
                new JsonObject
                {
                    ["content"] = new JsonObject
                    {
                        ["role"] = "model",
                        ["parts"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["functionCall"] = new JsonObject
                                {
                                    ["name"] = name,
                                    ["args"] = args
                                }
                            }
                        }
                    }
                }
            }
        };
        return new GeminiCallResult(true, payload, 200, null, "gemini-test", 15, promptTokens, outputTokens);
    }

    [Fact]
    public async Task RunAsync_ExecutesToolThenReturnsFinalTextAndAggregatesTokens()
    {
        var fake = new FakeGeminiHttpClient(new[]
        {
            FunctionCallResult("get_machines", new JsonObject(), promptTokens: 20, outputTokens: 10),
            TextResult("Hiện có 2 máy đang online.", promptTokens: 35, outputTokens: 12)
        });

        var contents = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray { new JsonObject { ["text"] = "Kiểm tra máy" } }
            }
        };

        int toolExecutions = 0;
        var result = await GeminiToolLoop.RunAsync(
            fake,
            "TestAgent",
            "sys",
            contents,
            new JsonArray(),
            maxTurns: 4,
            (fn, args, ct) =>
            {
                toolExecutions++;
                Assert.Equal("get_machines", fn);
                return Task.FromResult<JsonNode>(new JsonObject { ["online"] = 2 });
            },
            NullLogger.Instance);

        Assert.True(result.IsSuccess);
        Assert.False(result.MaxTurnsReached);
        Assert.Equal("Hiện có 2 máy đang online.", result.Text);
        Assert.Equal(1, toolExecutions);
        Assert.Equal(2, fake.CallCount);
        Assert.Equal(55, result.TotalPromptTokens);
        Assert.Equal(22, result.TotalOutputTokens);
        Assert.False(string.IsNullOrWhiteSpace(result.TraceId));
    }

    [Fact]
    public async Task RunAsync_StopsEarlyWhenRepeatedToolFailuresHitLimit()
    {
        var fake = new FakeGeminiHttpClient(new[]
        {
            FunctionCallResult("broken_tool", new JsonObject()),
            FunctionCallResult("broken_tool", new JsonObject()),
            FunctionCallResult("broken_tool", new JsonObject()),
            TextResult("Should not reach")
        });

        var contents = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray { new JsonObject { ["text"] = "Run broken tool" } }
            }
        };

        int toolExecutions = 0;
        var result = await GeminiToolLoop.RunAsync(
            fake,
            "TestAgent",
            "sys",
            contents,
            new JsonArray(),
            maxTurns: 5,
            (fn, args, ct) =>
            {
                toolExecutions++;
                return Task.FromResult<JsonNode>(new JsonObject { ["error"] = "db_unavailable" });
            },
            NullLogger.Instance,
            maxDurationSeconds: 30,
            maxRepeatedFailures: 2);

        Assert.False(result.IsSuccess);
        Assert.Equal(2, toolExecutions);
        Assert.Equal(2, fake.CallCount);
        Assert.Contains("lỗi liên tiếp", result.ErrorMessage);
    }

    [Fact]
    public async Task RunAsync_PropagatesClientErrorImmediately()
    {
        var fake = new FakeGeminiHttpClient(new[]
        {
            new GeminiCallResult(false, null, 429, "Gemini API đang quá tải (429).", "gemini-test", 5, 0, 0)
        });

        var contents = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray { new JsonObject { ["text"] = "Hi" } }
            }
        };

        var result = await GeminiToolLoop.RunAsync(
            fake,
            "TestAgent",
            "sys",
            contents,
            new JsonArray(),
            maxTurns: 3,
            (fn, args, ct) => Task.FromResult<JsonNode>(new JsonObject()),
            NullLogger.Instance);

        Assert.False(result.IsSuccess);
        Assert.Equal("Gemini API đang quá tải (429).", result.ErrorMessage);
        Assert.Equal(1, fake.CallCount);
    }

    [Fact]
    public async Task RunAsync_StopsWhenTokenBudgetExceeded()
    {
        var fake = new FakeGeminiHttpClient(new[]
        {
            FunctionCallResult("get_machines", new JsonObject(), promptTokens: 400, outputTokens: 200),
            TextResult("Should not run")
        });

        var contents = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray { new JsonObject { ["text"] = "Check" } }
            }
        };

        var result = await GeminiToolLoop.RunAsync(
            fake,
            "TestAgent",
            "sys",
            contents,
            new JsonArray(),
            maxTurns: 4,
            (fn, args, ct) => Task.FromResult<JsonNode>(new JsonObject { ["ok"] = true }),
            NullLogger.Instance,
            maxDurationSeconds: 30,
            maxRepeatedFailures: 2,
            ct: CancellationToken.None,
            maxTotalTokens: 500);

        Assert.False(result.IsSuccess);
        Assert.Equal(1, fake.CallCount);
        Assert.Contains("ngân sách token", result.ErrorMessage);
    }
}
