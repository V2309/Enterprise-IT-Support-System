using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskPilot.Server.Services.Knowledge
{
    public record TavilySearchResult(string Title, string Url, string Content, double Score);

    /// <summary>
    /// HTTP client for Tavily Web Search API, used as an automatic RAG fallback
    /// only when internal Knowledge Base documents do not match the user's query.
    /// </summary>
    public class TavilySearchService
    {
        private const string SearchEndpoint = "https://api.tavily.com/search";

        private readonly HttpClient _http;
        private readonly TavilyOptions _options;
        private readonly IConfiguration _configuration;
        private readonly ILogger<TavilySearchService> _logger;

        public TavilySearchService(
            HttpClient http,
            IOptions<TavilyOptions> options,
            IConfiguration configuration,
            ILogger<TavilySearchService> logger)
        {
            _http = http;
            _options = options.Value;
            _configuration = configuration;
            _logger = logger;
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(ResolveApiKey());

        private string? ResolveApiKey()
        {
            if (!string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                return _options.ApiKey.Trim();
            }

            var fromConfig = _configuration["TAVILY_API_KEY"];
            if (!string.IsNullOrWhiteSpace(fromConfig))
            {
                return fromConfig.Trim();
            }

            var fromEnv = Environment.GetEnvironmentVariable("TAVILY_API_KEY");
            return string.IsNullOrWhiteSpace(fromEnv) ? null : fromEnv.Trim();
        }

        public virtual async Task<List<TavilySearchResult>> SearchAsync(
            string query,
            int? maxResults = null,
            CancellationToken ct = default)
        {
            var results = new List<TavilySearchResult>();
            if (string.IsNullOrWhiteSpace(query)) return results;

            var apiKey = ResolveApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                return results;
            }

            int count = Math.Clamp(maxResults ?? _options.MaxResults, 1, 8);
            string depth = string.Equals(_options.SearchDepth, "advanced", StringComparison.OrdinalIgnoreCase)
                ? "advanced"
                : "basic";
            int timeoutSec = Math.Clamp(_options.TimeoutSeconds, 4, 30);

            var payload = JsonSerializer.Serialize(new
            {
                api_key = apiKey,
                query = query.Trim(),
                search_depth = depth,
                max_results = count,
                include_answer = false
            });

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, SearchEndpoint)
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };

                using var res = await _http.SendAsync(req, timeoutCts.Token);
                var body = await res.Content.ReadAsStringAsync(timeoutCts.Token);

                if (!res.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "[TavilySearch] Non-success HTTP {StatusCode}: {Body}",
                        (int)res.StatusCode,
                        body.Length > 250 ? body[..250] : body);
                    return results;
                }

                var root = JsonNode.Parse(body);
                var items = root?["results"]?.AsArray();
                if (items == null) return results;

                foreach (var item in items)
                {
                    if (item == null) continue;
                    var title = item["title"]?.GetValue<string>()?.Trim();
                    var url = item["url"]?.GetValue<string>()?.Trim();
                    var content = item["content"]?.GetValue<string>()?.Trim();
                    double score = 0.0;
                    if (item["score"] != null)
                    {
                        try { score = Math.Clamp(item["score"]!.GetValue<double>(), 0.0, 1.0); }
                        catch { score = 0.0; }
                    }

                    if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(content))
                    {
                        continue;
                    }

                    results.Add(new TavilySearchResult(
                        string.IsNullOrWhiteSpace(title) ? url : title,
                        url,
                        content,
                        score));
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning("[TavilySearch] Request timed out after {TimeoutSec}s for query '{Query}'", timeoutSec, query);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "[TavilySearch] Network error while calling Tavily API");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[TavilySearch] Unexpected error while parsing Tavily response");
            }

            return results;
        }
    }
}
