using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Shared.DTO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services.Knowledge
{
    public interface IKnowledgeBaseService
    {
        Task<List<KnowledgeArticleDto>> GetAllAsync(string? category = null, bool? isActive = null, string? search = null, CancellationToken ct = default);
        Task<KnowledgeArticleDto?> GetByIdAsync(Guid id, CancellationToken ct = default);
        Task<KnowledgeArticleDto> CreateAsync(KnowledgeArticleUpsertRequest request, CancellationToken ct = default);
        Task<KnowledgeArticleDto?> UpdateAsync(Guid id, KnowledgeArticleUpsertRequest request, CancellationToken ct = default);
        Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);
        Task<List<KnowledgeSearchHitDto>> SearchAsync(string query, int topK = 3, double minScore = 0.20, CancellationToken ct = default);
        Task<KnowledgeAskResponseDto> AskAsync(string query, int topK = 3, CancellationToken ct = default);
    }

    /// <summary>
    /// Feature #56: Internal IT Knowledge Base powered by Hybrid RAG
    /// (Gemini Vector Embeddings + Vietnamese accent-insensitive keyword scoring on PostgreSQL).
    /// </summary>
    public class KnowledgeBaseService : IKnowledgeBaseService
    {
        private readonly AppDbContext _db;
        private readonly GeminiHttpClient _gemini;
        private readonly OpenAiFallbackClient? _openAi;
        private readonly ILogger<KnowledgeBaseService> _logger;

        public KnowledgeBaseService(
            AppDbContext db,
            GeminiHttpClient gemini,
            ILogger<KnowledgeBaseService> logger,
            OpenAiFallbackClient? openAi = null)
        {
            _db = db;
            _gemini = gemini;
            _logger = logger;
            _openAi = openAi;
        }

        public async Task<List<KnowledgeArticleDto>> GetAllAsync(
            string? category = null,
            bool? isActive = null,
            string? search = null,
            CancellationToken ct = default)
        {
            var query = _db.KnowledgeArticles
                .AsNoTracking()
                .Include(a => a.Chunks)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(category) && !category.Equals("All", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(a => a.Category == category);
            }

            if (isActive.HasValue)
            {
                query = query.Where(a => a.IsActive == isActive.Value);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{search.Trim()}%";
                query = query.Where(a =>
                    EF.Functions.ILike(a.Title, pattern) ||
                    EF.Functions.ILike(a.Tags, pattern) ||
                    EF.Functions.ILike(a.Content, pattern));
            }

            var items = await query
                .OrderByDescending(a => a.UpdatedAt)
                .ToListAsync(ct);

            return items.Select(ToDto).ToList();
        }

        public async Task<KnowledgeArticleDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            var entity = await _db.KnowledgeArticles
                .AsNoTracking()
                .Include(a => a.Chunks)
                .FirstOrDefaultAsync(a => a.Id == id, ct);

            return entity == null ? null : ToDto(entity);
        }

        public async Task<KnowledgeArticleDto> CreateAsync(KnowledgeArticleUpsertRequest request, CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            var article = new KnowledgeArticle
            {
                Id = Guid.NewGuid(),
                Title = request.Title.Trim(),
                Category = NormalizeCategory(request.Category),
                Tags = (request.Tags ?? string.Empty).Trim(),
                Content = request.Content.Trim(),
                Author = string.IsNullOrWhiteSpace(request.Author) ? "IT Admin" : request.Author.Trim(),
                IsActive = request.IsActive,
                CreatedAt = now,
                UpdatedAt = now
            };

            article.Chunks = await BuildIndexedChunksAsync(article, ct);

            _db.KnowledgeArticles.Add(article);
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation(
                "[KnowledgeBase] Created article '{Title}' ({Chunks} chunks, vector={HasVector})",
                article.Title, article.Chunks.Count, article.Chunks.Any(c => !string.IsNullOrEmpty(c.EmbeddingJson)));

            return ToDto(article);
        }

        public async Task<KnowledgeArticleDto?> UpdateAsync(Guid id, KnowledgeArticleUpsertRequest request, CancellationToken ct = default)
        {
            var article = await _db.KnowledgeArticles
                .Include(a => a.Chunks)
                .FirstOrDefaultAsync(a => a.Id == id, ct);

            if (article == null) return null;

            article.Title = request.Title.Trim();
            article.Category = NormalizeCategory(request.Category);
            article.Tags = (request.Tags ?? string.Empty).Trim();
            article.Content = request.Content.Trim();
            article.Author = string.IsNullOrWhiteSpace(request.Author) ? article.Author : request.Author.Trim();
            article.IsActive = request.IsActive;
            article.UpdatedAt = DateTime.UtcNow;

            _db.KnowledgeChunks.RemoveRange(article.Chunks);
            article.Chunks = await BuildIndexedChunksAsync(article, ct);
            _db.KnowledgeChunks.AddRange(article.Chunks);

            await _db.SaveChangesAsync(ct);
            return ToDto(article);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
        {
            var article = await _db.KnowledgeArticles.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (article == null) return false;

            _db.KnowledgeArticles.Remove(article);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        public async Task<List<KnowledgeSearchHitDto>> SearchAsync(
            string query,
            int topK = 3,
            double minScore = 0.20,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(query)) return new List<KnowledgeSearchHitDto>();

            var activeChunks = await _db.KnowledgeChunks
                .AsNoTracking()
                .Include(c => c.Article)
                .Where(c => c.Article.IsActive)
                .ToListAsync(ct);

            if (activeChunks.Count == 0) return new List<KnowledgeSearchHitDto>();

            var queryTokens = TextChunker.Tokenize(query);
            var normalizedQuery = TextChunker.RemoveDiacritics(query).Trim();

            float[]? queryVector = null;
            if (activeChunks.Any(c => !string.IsNullOrEmpty(c.EmbeddingJson)))
            {
                queryVector = await TryGetEmbeddingAsync(query, ct);
            }

            var scored = new List<KnowledgeSearchHitDto>(activeChunks.Count);
            foreach (var chunk in activeChunks)
            {
                double keywordScore = TextChunker.ComputeKeywordScore(
                    queryTokens,
                    normalizedQuery,
                    chunk.Article.Title,
                    chunk.Article.Tags,
                    chunk.Content);

                double finalScore = keywordScore;
                string mode = "Keyword";

                if (queryVector != null && !string.IsNullOrEmpty(chunk.EmbeddingJson))
                {
                    var chunkVector = TryDeserializeVector(chunk.EmbeddingJson);
                    if (chunkVector != null && chunkVector.Length == queryVector.Length)
                    {
                        double vectorScore = TextChunker.ComputeCosineSimilarity(queryVector, chunkVector);
                        finalScore = (0.62 * vectorScore) + (0.38 * keywordScore);
                        mode = keywordScore > 0 ? "Hybrid" : "Vector";
                    }
                }

                if (finalScore >= minScore)
                {
                    scored.Add(new KnowledgeSearchHitDto
                    {
                        ArticleId = chunk.ArticleId,
                        Title = chunk.Article.Title,
                        Category = chunk.Article.Category,
                        Snippet = chunk.Content,
                        Score = Math.Round(finalScore, 3),
                        MatchMode = mode
                    });
                }
            }

            // Pick best chunk per article so context covers distinct SOP documents
            return scored
                .OrderByDescending(h => h.Score)
                .GroupBy(h => h.ArticleId)
                .Select(g => g.First())
                .Take(Math.Clamp(topK, 1, 10))
                .ToList();
        }

        public async Task<KnowledgeAskResponseDto> AskAsync(string query, int topK = 3, CancellationToken ct = default)
        {
            var logs = new List<string>();
            var totalSw = System.Diagnostics.Stopwatch.StartNew();

            if (string.IsNullOrWhiteSpace(query))
            {
                return new KnowledgeAskResponseDto
                {
                    Answer = "Vui lòng nhập câu hỏi cần tra cứu trong Kho Kiến thức IT."
                };
            }

            var searchSw = System.Diagnostics.Stopwatch.StartNew();
            var rawHits = await SearchAsync(query, topK: Math.Clamp(topK, 1, 5), minScore: 0.20, ct);
            searchSw.Stop();

            if (rawHits.Count == 0)
            {
                logs.Add($"[1] Truy xuất Hybrid RAG ({searchSw.ElapsedMilliseconds} ms): Không tìm thấy tài liệu nào đạt ngưỡng khớp.");
                return new KnowledgeAskResponseDto
                {
                    Answer = "Không tìm thấy tài liệu nội bộ nào phù hợp với câu hỏi của bạn. Bạn có thể bổ sung thêm bài hướng dẫn SOP mới vào Kho Kiến thức IT.",
                    ModelUsed = "None",
                    LatencyMs = totalSw.ElapsedMilliseconds,
                    PipelineLogs = logs
                };
            }

            // Lọc bớt các tài liệu nhiễu có độ khớp quá thấp so với kết quả đứng đầu
            double topScore = rawHits[0].Score;
            var citations = rawHits
                .Where((h, idx) => idx == 0 || h.Score >= Math.Max(0.28, topScore - 0.14))
                .Take(3)
                .ToList();

            logs.Add($"[1] Truy xuất {citations[0].MatchMode} RAG ({searchSw.ElapsedMilliseconds} ms): Chọn {citations.Count} tài liệu khớp nhất (cao nhất {citations[0].ScorePercentDisplay}).");

            // Lấy toàn bộ nội dung bài viết top đầu (tối đa 2500 ký tự/bài) để AI tổng hợp đầy đủ, không bị thiếu chi tiết do cắt đoạn
            var topArticleIds = citations.Select(c => c.ArticleId).ToList();
            var fullArticles = await _db.KnowledgeArticles
                .AsNoTracking()
                .Where(a => topArticleIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, ct);

            var contextBlocks = string.Join("\n\n---\n\n", citations.Select((c, idx) =>
            {
                var body = fullArticles.TryGetValue(c.ArticleId, out var art)
                    ? (art.Content.Length > 2500 ? art.Content[..2500] : art.Content)
                    : c.Snippet;
                return $"[Tài liệu #{idx + 1}: {c.Title}]\n{body}";
            }));

            if (_openAi?.IsConfigured != true && !_gemini.IsConfigured)
            {
                logs.Add("[2] Chưa cấu hình API Key OpenAI/Gemini → hiển thị trích đoạn trực tiếp.");
                var fallback = $"Theo tài liệu **{citations[0].Title}**:\n\n{citations[0].CleanSnippet}";
                return new KnowledgeAskResponseDto
                {
                    Answer = fallback,
                    ModelUsed = "Keyword-Only",
                    LatencyMs = totalSw.ElapsedMilliseconds,
                    Citations = citations,
                    PipelineLogs = logs
                };
            }

            var systemPrompt =
                "Bạn là trợ lý tra cứu Kho Kiến thức IT nội bộ (DeskPilot RAG).\n" +
                "Hãy trả lời câu hỏi của người dùng bằng tiếng Việt tự nhiên, mạch lạc, trình bày đẹp bằng Markdown (dùng **in đậm** cho thông số quan trọng, `code` cho IP/mật khẩu/đường dẫn và gạch đầu dòng rõ ràng).\n" +
                "QUY TẮC BẮT BUỘC:\n" +
                "1. CHỈ sử dụng thông tin có trong các tài liệu nội bộ được cung cấp bên dưới. Không bịa thêm thông số.\n" +
                "2. Trả lời đầy đủ mọi ý trong câu hỏi nếu tài liệu có đề cập.\n" +
                "3. Cuối câu trả lời, luôn ghi ngắn gọn nguồn trích dẫn dạng: *Nguồn tham khảo: ...*\n\n" +
                contextBlocks;

            var contents = new System.Text.Json.Nodes.JsonArray
            {
                new System.Text.Json.Nodes.JsonObject
                {
                    ["role"] = "user",
                    ["parts"] = new System.Text.Json.Nodes.JsonArray
                    {
                        new System.Text.Json.Nodes.JsonObject { ["text"] = query.Trim() }
                    }
                }
            };

            var traceId = Guid.NewGuid().ToString("N")[..8];
            var emptyTools = new System.Text.Json.Nodes.JsonArray();

            // Giới hạn tổng thời gian tổng hợp câu trả lời tối đa 22 giây để UI không bao giờ bị timeout 45s
            using var genCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            genCts.CancelAfter(TimeSpan.FromSeconds(22));

            GeminiCallResult res;
            if (_openAi?.IsConfigured == true)
            {
                res = await _openAi.CallAsync(systemPrompt, contents, emptyTools, traceId, genCts.Token);
                if (res.IsSuccess)
                {
                    logs.Add($"[2] Tổng hợp câu trả lời bằng {res.ModelUsed}: Thành công ({res.LatencyMs} ms).");
                }
                else
                {
                    logs.Add($"[2] {res.ModelUsed} thất bại (HTTP {res.StatusCode}, {res.LatencyMs} ms) → Chuyển sang Gemini fallback...");
                    if (_gemini.IsConfigured && !genCts.IsCancellationRequested)
                    {
                        res = await _gemini.CallGeminiAsync(systemPrompt, contents, emptyTools, traceId, genCts.Token);
                        logs.Add(res.IsSuccess
                            ? $"[3] Fallback {res.ModelUsed}: Thành công ({res.LatencyMs} ms)."
                            : $"[3] Fallback {res.ModelUsed}: Thất bại (HTTP {res.StatusCode}).");
                    }
                }
            }
            else
            {
                res = await _gemini.CallGeminiAsync(systemPrompt, contents, emptyTools, traceId, genCts.Token);
                logs.Add(res.IsSuccess
                    ? $"[2] Tổng hợp câu trả lời bằng {res.ModelUsed}: Thành công ({res.LatencyMs} ms)."
                    : $"[2] {res.ModelUsed} thất bại (HTTP {res.StatusCode}, {res.LatencyMs} ms).");
            }

            string? generated = res.Payload?["candidates"]?[0]?["content"]?["parts"]?
                .AsArray()
                .Select(p => p?["text"]?.GetValue<string>())
                .FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));

            if (!res.IsSuccess || string.IsNullOrWhiteSpace(generated))
            {
                logs.Add("[Fallback] Hiển thị trích đoạn trực tiếp từ tài liệu khớp nhất.");
                generated = $"Không gọi được AI tổng hợp lúc này ({res.UserError ?? $"HTTP {res.StatusCode}"}). Trích đoạn khớp nhất từ **{citations[0].Title}**:\n\n{citations[0].CleanSnippet}";
            }

            totalSw.Stop();
            return new KnowledgeAskResponseDto
            {
                Answer = generated.Trim(),
                ModelUsed = res.ModelUsed,
                LatencyMs = totalSw.ElapsedMilliseconds,
                Citations = citations,
                PipelineLogs = logs
            };
        }

        private async Task<List<KnowledgeChunk>> BuildIndexedChunksAsync(KnowledgeArticle article, CancellationToken ct)
        {
            var pieces = TextChunker.Chunk(article.Content);
            var chunks = new List<KnowledgeChunk>(pieces.Count);

            for (int i = 0; i < pieces.Count; i++)
            {
                var chunkText = pieces[i];
                var textToEmbed = $"{article.Title}\n{article.Tags}\n{chunkText}";
                var vector = await TryGetEmbeddingAsync(textToEmbed, ct);

                chunks.Add(new KnowledgeChunk
                {
                    Id = Guid.NewGuid(),
                    ArticleId = article.Id,
                    ChunkIndex = i,
                    Content = chunkText,
                    EmbeddingJson = vector != null ? JsonSerializer.Serialize(vector) : null,
                    CreatedAt = DateTime.UtcNow
                });
            }

            return chunks;
        }

        private async Task<float[]?> TryGetEmbeddingAsync(string text, CancellationToken ct)
        {
            if (_openAi?.IsConfigured == true)
            {
                var openAiVec = await _openAi.TryGetEmbeddingAsync(text, ct);
                if (openAiVec != null) return openAiVec;
            }
            return await _gemini.TryGetEmbeddingAsync(text, ct);
        }

        private static float[]? TryDeserializeVector(string json)
        {
            try
            {
                return JsonSerializer.Deserialize<float[]>(json);
            }
            catch
            {
                return null;
            }
        }

        private static string NormalizeCategory(string? category) => (category?.Trim()) switch
        {
            "Network" or "Printer" or "Software" or "Hardware" or "Security" or "Policy" or "General" => category.Trim(),
            _ => "General"
        };

        private static KnowledgeArticleDto ToDto(KnowledgeArticle a) => new()
        {
            Id = a.Id,
            Title = a.Title,
            Category = a.Category,
            Tags = a.Tags,
            Content = a.Content,
            Author = a.Author,
            IsActive = a.IsActive,
            ChunkCount = a.Chunks?.Count ?? 0,
            HasEmbeddings = a.Chunks?.Any(c => !string.IsNullOrEmpty(c.EmbeddingJson)) ?? false,
            CreatedAt = a.CreatedAt,
            UpdatedAt = a.UpdatedAt
        };
    }
}
