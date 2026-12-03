using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Services.Agent;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace DeskPilot.Tests;

public class OpenAiFallbackClientTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly string _responseJson;
        private readonly HttpStatusCode _statusCode;

        public StubHttpMessageHandler(string responseJson, HttpStatusCode statusCode = HttpStatusCode.OK)
        {
            _responseJson = responseJson;
            _statusCode = statusCode;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_responseJson, Encoding.UTF8, "application/json")
            });
        }
    }

    [Fact]
    public void BuildOpenAiPayload_NormalizesToolSchemaTypesAndFunctionTurns()
    {
        var contents = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray { new JsonObject { ["text"] = "Kiểm tra máy" } }
            },
            new JsonObject
            {
                ["role"] = "model",
                ["parts"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["functionCall"] = new JsonObject
                        {
                            ["name"] = "get_machines",
                            ["args"] = new JsonObject { ["only_online"] = true }
                        }
                    }
                }
            },
            new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["functionResponse"] = new JsonObject
                        {
                            ["name"] = "get_machines",
                            ["response"] = new JsonObject { ["count"] = 3 }
                        }
                    }
                }
            }
        };

        var tools = new JsonArray
        {
            new JsonObject
            {
                ["functionDeclarations"] = new JsonArray
                {
                    GeminiToolLoop.BuildToolSchema("get_machines", "Lấy máy", new JsonObject
                    {
                        ["only_online"] = new JsonObject { ["type"] = "BOOLEAN" }
                    })
                }
            }
        };

        var payload = OpenAiFallbackClient.BuildOpenAiPayload("sys", contents, tools, "gpt-4o-mini");

        var messages = payload["messages"]!.AsArray();
        Assert.Equal(4, messages.Count);
        Assert.Equal("system", messages[0]!["role"]!.GetValue<string>());
        Assert.Equal("assistant", messages[2]!["role"]!.GetValue<string>());
        Assert.Equal("tool", messages[3]!["role"]!.GetValue<string>());
        Assert.Equal("call_1", messages[3]!["tool_call_id"]!.GetValue<string>());

        var schemaType = payload["tools"]![0]!["function"]!["parameters"]!["type"]!.GetValue<string>();
        Assert.Equal("object", schemaType);
    }

    [Fact]
    public void ConvertOpenAiResponseToGemini_MapsToolCallsToFunctionCallParts()
    {
        var openAiJson = JsonNode.Parse("""
        {
          "choices": [
            {
              "message": {
                "role": "assistant",
                "content": null,
                "tool_calls": [
                  {
                    "id": "call_abc",
                    "type": "function",
                    "function": {
                      "name": "get_active_tickets",
                      "arguments": "{}"
                    }
                  }
                ]
              }
            }
          ]
        }
        """);

        var gemini = OpenAiFallbackClient.ConvertOpenAiResponseToGemini(openAiJson);
        var part = gemini["candidates"]![0]!["content"]!["parts"]![0]!;
        Assert.Equal("get_active_tickets", part["functionCall"]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task CallAsync_ReturnsSuccessAndTokensFromOpenAiResponse()
    {
        var json = """
        {
          "choices": [
            {
              "message": {
                "role": "assistant",
                "content": "Hệ thống đang ổn định."
              }
            }
          ],
          "usage": {
            "prompt_tokens": 42,
            "completion_tokens": 11
          }
        }
        """;

        var http = new HttpClient(new StubHttpMessageHandler(json));
        var client = new OpenAiFallbackClient(
            http,
            Options.Create(new OpenAiOptions { ApiKey = "sk-test", Model = "gpt-4o-mini" }),
            NullLogger<OpenAiFallbackClient>.Instance);

        var contents = new JsonArray
        {
            new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray { new JsonObject { ["text"] = "Ping" } }
            }
        };

        var result = await client.CallAsync("sys", contents, new JsonArray(), "trace123", CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal("openai:gpt-4o-mini", result.ModelUsed);
        Assert.Equal(42, result.PromptTokens);
        Assert.Equal(11, result.OutputTokens);
        var text = result.Payload!["candidates"]![0]!["content"]!["parts"]![0]!["text"]!.GetValue<string>();
        Assert.Equal("Hệ thống đang ổn định.", text);
    }
}
