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
        Task<KnowledgeAskResponseDto> AskAsync(string query, int topK = 3, IReadOnlyList<KnowledgeChatTurnDto>? history = null, CancellationToken ct = default);
        Task<KnowledgeAskResponseDto> AskStreamAsync(string query, int topK, IReadOnlyList<KnowledgeChatTurnDto>? history, Func<string, Task> onDelta, CancellationToken ct = default);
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
        private readonly TavilySearchService? _tavily;
        private readonly KnowledgeSearchIndex _index;
        private readonly ILogger<KnowledgeBaseService> _logger;

        public KnowledgeBaseService(
            AppDbContext db,
            GeminiHttpClient gemini,
            ILogger<KnowledgeBaseService> logger,
            OpenAiFallbackClient? openAi = null,
            TavilySearchService? tavily = null,
            KnowledgeSearchIndex? searchIndex = null)
        {
            _db = db;
            _gemini = gemini;
            _logger = logger;
            _openAi = openAi;
            _tavily = tavily;
            _index = searchIndex ?? new KnowledgeSearchIndex();
        }

        public async Task<List<KnowledgeArticleDto>> GetAllAsync(
            string? category = null,
            bool? isActive = null,
            string? search = null,
            CancellationToken ct = default)
        {
            var query = _db.KnowledgeArticles
                .AsNoTracking()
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

            // SQL Projection trực tiếp: không kéo hàng chục MB chuỗi EmbeddingJson về RAM khi liệt kê 100+ tài liệu
            var currentModel = GeminiHttpClient.EmbeddingModelId;
            return await query
                .OrderByDescending(a => a.UpdatedAt)
                .Select(a => new KnowledgeArticleDto
                {
                    Id = a.Id,
                    Title = a.Title,
                    Category = a.Category,
                    Tags = a.Tags,
                    Content = a.Content,
                    Author = a.Author,
                    IsActive = a.IsActive,
                    ChunkCount = a.Chunks.Count,
                    HasEmbeddings = a.Chunks.Any() && a.Chunks.All(c => c.EmbeddingJson != null && c.EmbeddingJson != "" && c.EmbeddingModel == currentModel),
                    CreatedAt = a.CreatedAt,
                    UpdatedAt = a.UpdatedAt
                })
                .ToListAsync(ct);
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

            // Lưu ngay (tìm được bằng keyword tức thì), vector do KnowledgeEmbeddingSyncService nhúng nền theo lô
            article.Chunks = BuildChunks(article, previousChunks: null);

            _db.KnowledgeArticles.Add(article);
            await _db.SaveChangesAsync(ct);

            _index.Invalidate();
            if (article.IsActive && article.Chunks.Any(c => !KnowledgeEmbeddingText.HasCurrentEmbedding(c)))
            {
                _index.NotifySyncNeeded();
            }

            _logger.LogInformation(
                "[KnowledgeBase] Created article '{Title}' ({Chunks} chunks, chờ nhúng vector nền)",
                article.Title, article.Chunks.Count);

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

            // Tái sử dụng vector của các chunk không đổi nội dung (theo ContentHash) → chỉ nhúng lại phần thực sự thay đổi
            var previousChunks = article.Chunks.ToList();
            var newChunks = BuildChunks(article, previousChunks);
            _db.KnowledgeChunks.RemoveRange(previousChunks);
            article.Chunks = newChunks;
            _db.KnowledgeChunks.AddRange(newChunks);

            await _db.SaveChangesAsync(ct);

            int reused = newChunks.Count(KnowledgeEmbeddingText.HasCurrentEmbedding);
            _logger.LogInformation(
                "[KnowledgeBase] Updated article '{Title}': {Reused}/{Total} chunk tái sử dụng vector, {Pending} chunk chờ nhúng nền",
                article.Title, reused, newChunks.Count, newChunks.Count - reused);

            _index.Invalidate();
            if (article.IsActive && reused < newChunks.Count)
            {
                _index.NotifySyncNeeded();
            }

            return ToDto(article);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
        {
            var article = await _db.KnowledgeArticles.FirstOrDefaultAsync(a => a.Id == id, ct);
            if (article == null) return false;

            _db.KnowledgeArticles.Remove(article);
            await _db.SaveChangesAsync(ct);
            _index.Invalidate();
            return true;
        }

        public async Task<List<KnowledgeSearchHitDto>> SearchAsync(
            string query,
            int topK = 3,
            double minScore = 0.20,
            CancellationToken ct = default)
        {
            var (stats, _, _) = await SearchInternalAsync(query, topK, minScore, ct);
            return stats.Hits;
        }

        private async Task<(RagIndexSearchStats Stats, bool VectorCacheHit, long EmbedElapsedMs)> SearchInternalAsync(
            string query,
            int topK,
            double minScore,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return (new RagIndexSearchStats(new List<KnowledgeSearchHitDto>(), 0, 0, 0), false, 0);
            }

            float[]? queryVector = null;
            bool cacheHit = false;
            long embedMs = 0;

            if (await _index.HasAnyEmbeddingsAsync(_db, ct))
            {
                if (_index.TryGetCachedQueryVector(query, out queryVector))
                {
                    cacheHit = true;
                }
                else
                {
                    var embSw = System.Diagnostics.Stopwatch.StartNew();
                    // Chỉ dùng đúng model embedding của kho; lỗi → null → tìm kiếm keyword-only
                    queryVector = await _gemini.TryGetEmbeddingAsync(query, ct, GeminiHttpClient.TaskRetrievalQuery);
                    embSw.Stop();
                    embedMs = embSw.ElapsedMilliseconds;
                    if (queryVector != null)
                    {
                        _index.CacheQueryVector(query, queryVector);
                    }
                }
            }

            var stats = await _index.SearchAsync(_db, query, queryVector, topK, minScore, ct);
            return (stats, cacheHit, embedMs);
        }

        private const string NoCitationsMarker = "[[NO_CITATIONS]]";

        private static readonly HashSet<string> CasualExactPhrases = new(StringComparer.Ordinal)
        {
            "hi", "hello", "hey", "helo", "alo", "yo",
            "chao", "xin chao", "chao ban", "chao em", "chao anh", "chao chi", "chao ad", "chao admin", "chao bot", "chao ai",
            "chao buoi sang", "chao buoi chieu", "chao buoi toi",
            "good morning", "good afternoon", "good evening",
            "ban la", "ban la ai", "ban la gi", "ban ten gi", "ban ten la gi", "may la ai", "bot la ai", "ai day", "ai vay",
            "who are you", "what are you", "what is your name",
            "ban lam duoc gi", "ban co the lam gi", "ban giup duoc gi", "ban ho tro gi", "ban co chuc nang gi",
            "what can you do", "help", "gioi thieu ve ban", "gioi thieu ban than",
            "cam on", "cam on ban", "cam on nhieu", "cam on nhe", "cam on nha", "thank", "thanks", "thank you", "tks", "ty",
            "ok", "oke", "okay", "okie", "duoc roi", "hieu roi", "tot lam", "tuyet voi", "hay qua",
            "bye", "goodbye", "tam biet", "hen gap lai", "test", "ping"
        };

        private static readonly string[] CasualPrefixes =
        {
            "xin chao ", "chao ban ", "chao bot ", "chao ai ",
            "ban la ai", "ban ten ", "ban lam duoc ", "ban co the lam ",
            "cam on ", "thank you", "thanks ", "tam biet "
        };

        public Task<KnowledgeAskResponseDto> AskAsync(
            string query,
            int topK = 3,
            IReadOnlyList<KnowledgeChatTurnDto>? history = null,
            CancellationToken ct = default)
            => AskCoreAsync(query, topK, history, onDelta: null, ct);

        public Task<KnowledgeAskResponseDto> AskStreamAsync(
            string query,
            int topK,
            IReadOnlyList<KnowledgeChatTurnDto>? history,
            Func<string, Task> onDelta,
            CancellationToken ct = default)
            => AskCoreAsync(query, topK, history, onDelta, ct);

        private async Task<KnowledgeAskResponseDto> AskCoreAsync(
            string query,
            int topK,
            IReadOnlyList<KnowledgeChatTurnDto>? history,
            Func<string, Task>? onDelta,
            CancellationToken ct)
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

            var trimmedQuery = query.Trim();
            var sanitizedHistory = SanitizeHistory(history);
            bool isDeepMode = topK > 4;

            if (sanitizedHistory.Count > 0)
            {
                logs.Add($"[0] Ngữ cảnh hội thoại nén gọn ({sanitizedHistory.Count} lượt gần nhất).");
            }

            // 1. Fast-path 0 Token cho các câu chào hỏi / cảm ơn / xác nhận ngắn gọn (tiết kiệm 100% chi phí gọi LLM)
            if (IsCasualQuery(trimmedQuery))
            {
                if (TryBuildZeroTokenCasualReply(trimmedQuery, out var instantReply))
                {
                    totalSw.Stop();
                    logs.Add("[1] Phản hồi giao tiếp tức thời (Zero-Token Fast Path → tiết kiệm 100% token LLM).");
                    return new KnowledgeAskResponseDto
                    {
                        Answer = instantReply,
                        ModelUsed = "Zero-Token FastPath",
                        PipelineMode = "Casual",
                        LatencyMs = totalSw.ElapsedMilliseconds,
                        Citations = new List<KnowledgeSearchHitDto>(),
                        PipelineLogs = logs
                    };
                }

                logs.Add("[1] Nhận diện câu hỏi giao tiếp thông thường → trả lời trực tiếp, bỏ qua trích dẫn tài liệu.");
                    return await AnswerDirectlyWithoutCitationsAsync(trimmedQuery, sanitizedHistory, isCasual: true, logs, totalSw, onDelta, ct);
            }

            // 1.5. Answer Cache theo phiên bản tài liệu (chỉ áp dụng khi câu hỏi độc lập, không phụ thuộc đại từ lượt trước) → 0 Token!
            bool isStandaloneQuery = sanitizedHistory.Count == 0 || !IsFollowUpDependentQuery(trimmedQuery);
            if (isStandaloneQuery && _index.TryGetCachedAnswer(trimmedQuery, isDeepMode, out var cachedAnswer) && cachedAnswer != null)
            {
                totalSw.Stop();
                cachedAnswer.LatencyMs = Math.Max(1, totalSw.ElapsedMilliseconds);
                return cachedAnswer;
            }

            // Với câu hỏi nối tiếp ngắn (vd: "còn bước 2?", "lỗi đó sửa sao"), ghép ngữ cảnh câu hỏi trước để truy xuất chính xác
            var searchQuery = BuildContextualSearchQuery(trimmedQuery, sanitizedHistory);

            var searchSw = System.Diagnostics.Stopwatch.StartNew();
            var (searchStats, vectorCacheHit, embedMs) = await SearchInternalAsync(
                searchQuery,
                topK: Math.Clamp(topK, 1, 8),
                minScore: 0.20,
                ct);
            searchSw.Stop();

            var rawHits = searchStats.Hits;
            string cacheTag = vectorCacheHit
                ? " • EmbedCache: 0ms"
                : (embedMs > 0 ? $" • EmbedAPI: {embedMs}ms" : string.Empty);

            // 2. Lọc nhiễu theo ngưỡng liên quan: loại các kết quả chỉ khớp Vector điểm thấp (< 0.45)
            // và các kết quả Hybrid/Keyword điểm quá thấp (< 0.28)
            var relevantHits = rawHits
                .Where(IsRelevantHit)
                .ToList();

            if (relevantHits.Count == 0)
            {
                logs.Add(rawHits.Count == 0
                    ? $"[1] Quét In-Memory Index ({searchStats.ScannedChunks} đoạn / {searchStats.ScannedArticles} tài liệu trong {searchStats.SearchElapsedMs:0.0} ms{cacheTag}): Không tìm thấy tài liệu nội bộ nào khớp."
                    : $"[1] Quét In-Memory Index ({searchStats.ScannedChunks} đoạn / {searchStats.ScannedArticles} tài liệu trong {searchStats.SearchElapsedMs:0.0} ms{cacheTag}): Đã lọc bỏ {rawHits.Count} tài liệu độ khớp thấp (cao nhất {rawHits[0].ScorePercentDisplay}).");

                // 2.5. Chặn gửi truy vấn thông số / mật khẩu / cấu hình RIÊNG của nội bộ công ty ra Web Search bên ngoài (chống lộ thông tin + tiết kiệm 100% credit Tavily & token LLM)
                if (RagRelevance.IsInternalCompanySpecificQuery(searchQuery))
                {
                    totalSw.Stop();
                    logs.Add("[2] Nhận diện câu hỏi thông số/quy định riêng nội bộ công ty nhưng chưa có bài SOP khớp → chặn gọi Tavily Web Search (0 token).");
                    return BuildMissingInternalSopResponse(trimmedQuery, logs, totalSw);
                }

                // 3. Fallback sang Tavily Web Search chỉ khi không tìm thấy tài liệu nội bộ phù hợp (cho câu hỏi kỹ thuật IT chung)
                if (_tavily?.IsConfigured == true)
                {
                    logs.Add("[2] Không tìm thấy tài liệu nội bộ phù hợp → chuyển sang tra cứu Web qua Tavily Search...");
                    var webSw = System.Diagnostics.Stopwatch.StartNew();
                    var webResults = await _tavily.SearchAsync(searchQuery, Math.Clamp(topK, 3, 5), ct);
                    webSw.Stop();

                    if (webResults.Count > 0)
                    {
                        logs.Add($"[3] Tavily tìm thấy {webResults.Count} nguồn web ({webSw.ElapsedMilliseconds} ms) → tổng hợp câu trả lời.");
                        var webResp = await AnswerWithTavilyWebAsync(trimmedQuery, sanitizedHistory, webResults, logs, totalSw, onDelta, ct);
                        if (isStandaloneQuery && !string.IsNullOrWhiteSpace(webResp.Answer) && webResp.ModelUsed != "Tavily-Only")
                        {
                            _index.CacheAnswer(trimmedQuery, isDeepMode, webResp);
                        }
                        return webResp;
                    }

                    logs.Add($"[3] Tavily không trả về nguồn web phù hợp ({webSw.ElapsedMilliseconds} ms) → trả lời trực tiếp không gắn nguồn.");
                }
                else
                {
                    logs.Add("[2] Tavily Web Search chưa cấu hình API key → trả lời trực tiếp không gắn nguồn.");
                }

                return await AnswerDirectlyWithoutCitationsAsync(trimmedQuery, sanitizedHistory, isCasual: false, logs, totalSw, onDelta, ct);
            }

            // Chọn tài liệu thông minh theo độ tự tin (Adaptive Context Pruning) để giảm 45-65% input tokens thừa:
            // - Nếu bài #1 vượt trội rõ rệt (>= 0.60 và bỏ xa bài #2 >= 0.12 ở chế độ thường), chỉ gửi đúng bài #1!
            // - Chỉ mở rộng Neighbor-Window (Chunk ±1) cho bài #1 trọng tâm; các bài phụ (#2, #3) chỉ gửi đúng đoạn khớp gọn.
            int maxCitations = isDeepMode ? 5 : 3;
            int maxTotalContextChars = isDeepMode ? 7500 : 4200;
            int primaryWindowChars = isDeepMode ? 2400 : 1800;
            int secondarySnippetChars = isDeepMode ? 1100 : 700;

            double topScore = relevantHits[0].Score;
            List<KnowledgeSearchHitDto> citations;
            if (!isDeepMode && relevantHits.Count > 1 && topScore >= 0.60 && (topScore - relevantHits[1].Score) >= 0.12)
            {
                citations = new List<KnowledgeSearchHitDto> { relevantHits[0] };
            }
            else
            {
                citations = relevantHits
                    .Where((h, idx) => idx == 0 || h.Score >= Math.Max(0.34, topScore - 0.14))
                    .Take(maxCitations)
                    .ToList();
            }

            logs.Add($"[1] Quét In-Memory {citations[0].MatchMode} Index ({searchStats.ScannedChunks} đoạn / {searchStats.ScannedArticles} tài liệu trong {searchStats.SearchElapsedMs:0.0} ms, tổng {searchSw.ElapsedMilliseconds} ms{cacheTag}): Chọn {citations.Count} nguồn tối ưu (cao nhất {citations[0].ScorePercentDisplay}).");

            var formattedBlocks = new List<string>(citations.Count);
            int remainingChars = maxTotalContextChars;
            int usedContextChars = 0;

            for (int idx = 0; idx < citations.Count; idx++)
            {
                if (remainingChars < 200) break;

                var c = citations[idx];
                string blockBody;
                if (idx == 0)
                {
                    int allowance = Math.Min(primaryWindowChars, remainingChars);
                    blockBody = await _index.ExpandChunkWindowAsync(
                        _db,
                        c.ArticleId,
                        c.ChunkIndex,
                        allowance,
                        c.Snippet,
                        ct);
                }
                else
                {
                    int allowance = Math.Min(secondarySnippetChars, remainingChars);
                    blockBody = c.Snippet.Length > allowance
                        ? c.Snippet[..allowance].TrimEnd() + "…"
                        : c.Snippet;
                }

                formattedBlocks.Add($"[Tài liệu #{idx + 1}: {c.Title} • Đoạn #{c.ChunkIndex + 1}]\n{blockBody}");
                usedContextChars += blockBody.Length;
                remainingChars -= blockBody.Length;
            }

            var contextBlocks = string.Join("\n\n---\n\n", formattedBlocks);
            int estTokens = Math.Max(1, usedContextChars / 4);
            int budgetTokens = maxTotalContextChars / 4;
            logs.Add($"[2] Tối ưu Token ngữ cảnh: {usedContextChars} ký tự (~{estTokens} / trần {budgetTokens} tokens) từ {citations.Count}/{searchStats.ScannedArticles} tài liệu.");

            if (_openAi?.IsConfigured != true && !_gemini.IsConfigured)
            {
                logs.Add("[2] Chưa cấu hình API Key OpenAI/Gemini → hiển thị trích đoạn trực tiếp.");
                var fallback = $"Theo tài liệu **{citations[0].Title}**:\n\n{citations[0].CleanSnippet}";
                totalSw.Stop();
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
                "Bạn là **DeskPilot AI** — chuyên viên IT cấp cao.\n" +
                "QUY TẮC:\n" +
                "1. Trả lời tiếng Việt trọn vẹn, đi thẳng vào trọng tâm, không cắt cụt câu. Bám sát lịch sử hội thoại, không hỏi lại điều đã biết.\n" +
                "2. Định dạng Markdown rõ ràng: đánh số bước `1. 2. 3.`, **in đậm** thao tác chính, dùng `code` cho lệnh/IP/đường dẫn/mật khẩu, nêu lưu ý sửa lỗi nếu có.\n" +
                "3. Chỉ dùng thông tin có thật trong tài liệu bên dưới, tuyệt đối không bịa cấu hình nội bộ, không mở đầu rập khuôn.\n" +
                "4. Nếu câu hỏi không liên quan tài liệu bên dưới, đặt `[[NO_CITATIONS]]` ở dòng đầu tiên rồi trả lời tự nhiên.\n\n" +
                "=== TÀI LIỆU NỘI BỘ ===\n" +
                contextBlocks;

            var (res, generated) = await CallModelForRagAsync(systemPrompt, trimmedQuery, sanitizedHistory, logs, onDelta, ct);

            if (!string.IsNullOrWhiteSpace(generated) &&
                generated.Contains(NoCitationsMarker, StringComparison.OrdinalIgnoreCase))
            {
                generated = generated.Replace(NoCitationsMarker, string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
                citations.Clear();
                logs.Add("[4] AI xác định câu hỏi không cần trích dẫn tài liệu nội bộ → ẩn nguồn trích dẫn.");
            }

            bool canCache = res.IsSuccess && !string.IsNullOrWhiteSpace(generated) && isStandaloneQuery;

            if (!res.IsSuccess || string.IsNullOrWhiteSpace(generated))
            {
                if (citations.Count > 0)
                {
                    logs.Add("[Fallback] Hiển thị trích đoạn trực tiếp từ tài liệu khớp nhất.");
                    generated = $"Không gọi được AI tổng hợp lúc này ({res.UserError ?? $"HTTP {res.StatusCode}"}). Trích đoạn khớp nhất từ **{citations[0].Title}**:\n\n{citations[0].CleanSnippet}";
                }
                else
                {
                    generated = $"Không gọi được AI tổng hợp lúc này ({res.UserError ?? $"HTTP {res.StatusCode}"}). Vui lòng thử lại sau giây lát.";
                }
            }

            totalSw.Stop();
            var finalResponse = new KnowledgeAskResponseDto
            {
                Answer = generated.Trim(),
                ModelUsed = res.ModelUsed,
                PipelineMode = "Internal RAG",
                LatencyMs = totalSw.ElapsedMilliseconds,
                Citations = citations,
                PipelineLogs = logs
            };

            if (canCache)
            {
                _index.CacheAnswer(trimmedQuery, isDeepMode, finalResponse);
            }

            return finalResponse;
        }

        private static KnowledgeAskResponseDto BuildMissingInternalSopResponse(
            string trimmedQuery,
            List<string> logs,
            System.Diagnostics.Stopwatch totalSw)
        {
            return new KnowledgeAskResponseDto
            {
                Answer =
                    "Hiện **Kho Kiến thức IT nội bộ** chưa có bài hướng dẫn (SOP) khớp với thông số/quy định nội bộ bạn đang hỏi.\n\n" +
                    "- Để bảo mật, hệ thống **không** gửi câu hỏi chứa thông tin nội bộ ra công cụ tìm kiếm Web bên ngoài.\n" +
                    "- Bạn có thể kiểm tra lại từ khóa cụ thể hơn hoặc bổ sung bài viết SOP mới vào kho tài liệu.",
                ModelUsed = "Internal-Guard (0 token)",
                PipelineMode = "Internal Missing SOP",
                LatencyMs = Math.Max(1, totalSw.ElapsedMilliseconds),
                Citations = new List<KnowledgeSearchHitDto>(),
                PipelineLogs = logs
            };
        }

        private async Task<KnowledgeAskResponseDto> AnswerWithTavilyWebAsync(
            string trimmedQuery,
            IReadOnlyList<KnowledgeChatTurnDto> history,
            List<TavilySearchResult> webResults,
            List<string> logs,
            System.Diagnostics.Stopwatch totalSw,
            Func<string, Task>? onDelta,
            CancellationToken ct)
        {
            var webCitations = webResults.Select(r => new KnowledgeSearchHitDto
            {
                ArticleId = Guid.Empty,
                Title = r.Title,
                Category = "Web",
                MatchMode = "Tavily Web",
                Score = Math.Round(r.Score, 3),
                Snippet = r.Content.Length > 800 ? r.Content[..800].TrimEnd() + "…" : r.Content,
                SourceUrl = r.Url
            }).ToList();

            if (_openAi?.IsConfigured != true && !_gemini.IsConfigured)
            {
                logs.Add("[4] Chưa cấu hình API Key Gemini/OpenAI → hiển thị tóm tắt nguồn web trực tiếp.");
                totalSw.Stop();
                return new KnowledgeAskResponseDto
                {
                    Answer = $"Không tìm thấy tài liệu nội bộ phù hợp. Thông tin tham khảo từ web (**{webCitations[0].Title}**):\n\n{webCitations[0].CleanSnippet}",
                    ModelUsed = "Tavily-Only",
                    PipelineMode = "Tavily Web Fallback",
                    LatencyMs = totalSw.ElapsedMilliseconds,
                    Citations = webCitations,
                    PipelineLogs = logs
                };
            }

            var webContextBlocks = string.Join("\n\n---\n\n", webResults.Take(3).Select((r, idx) =>
            {
                var content = r.Content.Length > 850 ? r.Content[..850].TrimEnd() + "…" : r.Content;
                return $"[Web #{idx + 1}: {r.Title}]\n{content}";
            }));

            var webSystemPrompt =
                "Bạn là **DeskPilot AI** — chuyên viên IT cấp cao. Kho nội bộ chưa có bài SOP khớp nên tham khảo nguồn Web bên dưới.\n" +
                "QUY TẮC:\n" +
                "1. Bám sát ngữ cảnh hội thoại, trả lời tiếng Việt trọn vẹn bằng Markdown (ghi chú ngắn là thông tin tham khảo từ web, nêu nguyên nhân + từng bước khắc phục `1. 2. 3.`, dùng `code` cho lệnh/mã lỗi).\n" +
                "2. Chỉ dựa trên nguồn web bên dưới, không bịa thông số nội bộ công ty.\n\n" +
                webContextBlocks;

            var (res, generated) = await CallModelForRagAsync(webSystemPrompt, trimmedQuery, history, logs, onDelta, ct);

            if (!string.IsNullOrWhiteSpace(generated))
            {
                generated = generated.Replace(NoCitationsMarker, string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            }

            if (!res.IsSuccess || string.IsNullOrWhiteSpace(generated))
            {
                logs.Add("[Fallback] Không gọi được AI tổng hợp → hiển thị trích đoạn nguồn web đầu tiên.");
                generated = $"Không tìm thấy tài liệu nội bộ phù hợp. Trích đoạn tham khảo từ **{webCitations[0].Title}**:\n\n{webCitations[0].CleanSnippet}";
            }

            totalSw.Stop();
            return new KnowledgeAskResponseDto
            {
                Answer = generated.Trim(),
                ModelUsed = res.ModelUsed,
                PipelineMode = "Tavily Web Fallback",
                LatencyMs = totalSw.ElapsedMilliseconds,
                Citations = webCitations,
                PipelineLogs = logs
            };
        }

        private async Task<KnowledgeAskResponseDto> AnswerDirectlyWithoutCitationsAsync(
            string trimmedQuery,
            IReadOnlyList<KnowledgeChatTurnDto> history,
            bool isCasual,
            List<string> logs,
            System.Diagnostics.Stopwatch totalSw,
            Func<string, Task>? onDelta,
            CancellationToken ct)
        {
            if (_openAi?.IsConfigured != true && !_gemini.IsConfigured)
            {
                totalSw.Stop();
                return new KnowledgeAskResponseDto
                {
                    Answer = isCasual
                        ? "Chào bạn! Mình là trợ lý AI của **DeskPilot**. Mình có thể giúp bạn tra cứu tài liệu hướng dẫn IT nội bộ (SOP) về mạng, máy in, phần mềm và xử lý sự cố. Bạn đang cần hỗ trợ vấn đề gì?"
                        : "Hiện chưa tìm thấy tài liệu nội bộ phù hợp với câu hỏi của bạn trong Kho Kiến thức IT.",
                    ModelUsed = "None",
                    PipelineMode = isCasual ? "Casual" : "Direct",
                    LatencyMs = totalSw.ElapsedMilliseconds,
                    Citations = new List<KnowledgeSearchHitDto>(),
                    PipelineLogs = logs
                };
            }

            var systemPrompt = isCasual
                ? "Bạn là **DeskPilot AI** — trợ lý hỗ trợ kỹ thuật IT thông minh của hệ thống DeskPilot.\n" +
                  "Người dùng đang chào hỏi, hỏi về bạn hoặc trò chuyện thông thường. Hãy trả lời thật tự nhiên, thân thiện, **trọn vẹn đầy đủ câu** bằng tiếng Việt (khoảng 2–4 câu, tuyệt đối không trả lời cụt lủn như chỉ \"Chào bạn,\").\n" +
                  "- Luôn bám sát ngữ cảnh các tin nhắn trước đó nếu cuộc trò chuyện đang diễn ra.\n" +
                  "- Khi được hỏi giới thiệu, nêu ngắn gọn bạn có thể giúp tra cứu tài liệu SOP nội bộ (Wi-Fi, VPN, máy in, mượn thiết bị) và hỗ trợ xử lý sự cố IT nhanh chóng, rồi hỏi người dùng đang cần hỗ trợ gì. Không liệt kê dài dòng hay trích dẫn tài liệu."
                : "Bạn là **DeskPilot AI** — chuyên viên hỗ trợ kỹ thuật IT cấp cao của hệ thống DeskPilot.\n" +
                  "QUY TẮC BẮT BUỘC:\n" +
                  "1. Luôn nhớ và bám sát ngữ cảnh các tin nhắn trước đó trong cuộc trò chuyện; tuyệt đối không hỏi lại thông tin người dùng vừa cung cấp.\n" +
                  "2. Trả lời trọn vẹn, rõ ràng, chuyên nghiệp bằng tiếng Việt Markdown (không cắt cụt câu).\n" +
                  "3. Kho Kiến thức IT nội bộ hiện chưa có bài SOP khớp trực tiếp với câu hỏi này:\n" +
                  "   - Nếu đây là câu hỏi nối tiếp cuộc trò chuyện trước, câu hỏi kiến thức IT phổ thông hoặc giao tiếp bình thường: trả lời thẳng, đầy đủ và dễ áp dụng.\n" +
                  "   - Nếu người dùng hỏi thông số/quy trình riêng của công ty (mật khẩu Wi-Fi, IP máy in, cấu hình VPN nội bộ...): nói rõ chưa tìm thấy tài liệu nội bộ tương ứng và gợi ý thêm bài SOP hoặc từ khóa cụ thể.\n" +
                  "4. Tuyệt đối không bịa đặt thông số nội bộ của công ty.";

            var (res, generated) = await CallModelForRagAsync(systemPrompt, trimmedQuery, history, logs, onDelta, ct);

            if (!string.IsNullOrWhiteSpace(generated))
            {
                generated = generated.Replace(NoCitationsMarker, string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            }

            if (!res.IsSuccess || string.IsNullOrWhiteSpace(generated))
            {
                generated = isCasual
                    ? "Chào bạn! Mình là trợ lý AI của **DeskPilot**, sẵn sàng hỗ trợ bạn tra cứu tài liệu hướng dẫn IT nội bộ. Bạn cần mình giúp gì hôm nay?"
                    : "Hiện chưa tìm thấy tài liệu nội bộ phù hợp với câu hỏi của bạn trong Kho Kiến thức IT. Bạn có thể thử từ khóa khác hoặc bổ sung bài hướng dẫn SOP mới.";
            }

            totalSw.Stop();
            return new KnowledgeAskResponseDto
            {
                Answer = generated.Trim(),
                ModelUsed = res.ModelUsed,
                PipelineMode = isCasual ? "Casual" : "Direct",
                LatencyMs = totalSw.ElapsedMilliseconds,
                Citations = new List<KnowledgeSearchHitDto>(),
                PipelineLogs = logs
            };
        }

        private async Task<(GeminiCallResult Result, string? Text)> CallModelForRagAsync(
            string systemPrompt,
            string trimmedQuery,
            IReadOnlyList<KnowledgeChatTurnDto> history,
            List<string> logs,
            Func<string, Task>? onDelta,
            CancellationToken ct)
        {
            var contents = new System.Text.Json.Nodes.JsonArray();

            // Nạp lịch sử hội thoại theo đúng quy tắc luân phiên user/model của Gemini
            string? lastRole = null;
            foreach (var turn in history)
            {
                var role = turn.Role;
                if (contents.Count == 0 && role != "user")
                {
                    continue;
                }

                if (lastRole == role && contents.Count > 0)
                {
                    var prevText = contents[^1]?["parts"]?[0]?["text"]?.GetValue<string>() ?? string.Empty;
                    contents[^1]!["parts"]![0]!["text"] = $"{prevText}\n{turn.Content}";
                }
                else
                {
                    contents.Add(new System.Text.Json.Nodes.JsonObject
                    {
                        ["role"] = role,
                        ["parts"] = new System.Text.Json.Nodes.JsonArray
                        {
                            new System.Text.Json.Nodes.JsonObject { ["text"] = turn.Content }
                        }
                    });
                    lastRole = role;
                }
            }

            // Luôn kết thúc bằng lượt "user" hiện tại
            if (lastRole == "user" && contents.Count > 0)
            {
                var prevText = contents[^1]?["parts"]?[0]?["text"]?.GetValue<string>() ?? string.Empty;
                contents[^1]!["parts"]![0]!["text"] = $"{prevText}\n{trimmedQuery}";
            }
            else
            {
                contents.Add(new System.Text.Json.Nodes.JsonObject
                {
                    ["role"] = "user",
                    ["parts"] = new System.Text.Json.Nodes.JsonArray
                    {
                        new System.Text.Json.Nodes.JsonObject { ["text"] = trimmedQuery }
                    }
                });
            }

            var traceId = Guid.NewGuid().ToString("N")[..8];
            var emptyTools = new System.Text.Json.Nodes.JsonArray();

            // Giới hạn tổng thời gian tổng hợp câu trả lời tối đa 18 giây.
            // Đặc biệt: RAG đã có sẵn đoạn tài liệu khớp trong prompt nên tắt CoT nội bộ (thinkingBudget=0) + fail-fast (maxRetries=0, timeout=10s)
            // giúp gemini-2.5-flash trả lời trong ~1.5-3s thay vì ngồi nghĩ 10-25s hoặc retry chồng chéo!
            using var genCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            genCts.CancelAfter(TimeSpan.FromSeconds(22));

            if (onDelta != null)
            {
                // Buffer tối đa 22 ký tự đầu tiên để bóc ẩn dấu [[NO_CITATIONS]] nếu AI chèn vào dòng đầu
                var headBuf = new System.Text.StringBuilder();
                bool headFlushed = false;

                async Task HandleRawDelta(string piece)
                {
                    if (string.IsNullOrEmpty(piece)) return;
                    if (!headFlushed)
                    {
                        headBuf.Append(piece);
                        var snap = headBuf.ToString();
                        if (snap.Length < NoCitationsMarker.Length + 4 &&
                            NoCitationsMarker.StartsWith(snap.TrimStart(), StringComparison.OrdinalIgnoreCase))
                        {
                            return;
                        }
                        headFlushed = true;
                        var cleaned = snap.Replace(NoCitationsMarker, string.Empty, StringComparison.OrdinalIgnoreCase).TrimStart();
                        if (cleaned.Length > 0) await onDelta(cleaned);
                    }
                    else
                    {
                        await onDelta(piece);
                    }
                }

                var (streamRes, fullStreamText) = await _gemini.StreamGeminiTextAsync(
                    systemPrompt,
                    contents,
                    traceId,
                    HandleRawDelta,
                    genCts.Token,
                    thinkingBudget: 0,
                    attemptTimeoutSeconds: 18);

                if (!headFlushed && headBuf.Length > 0)
                {
                    var cleaned = headBuf.ToString().Replace(NoCitationsMarker, string.Empty, StringComparison.OrdinalIgnoreCase).TrimStart();
                    if (cleaned.Length > 0) await onDelta(cleaned);
                }

                logs.Add(streamRes.IsSuccess
                    ? $"[3] Tổng hợp Streaming SSE bằng {streamRes.ModelUsed}: {streamRes.LatencyMs} ms • Token: {streamRes.PromptTokens} in + {streamRes.OutputTokens} out = {streamRes.PromptTokens + streamRes.OutputTokens} tokens."
                    : $"[3] {streamRes.ModelUsed} streaming thất bại (HTTP {streamRes.StatusCode}, {streamRes.LatencyMs} ms).");

                return (streamRes, string.IsNullOrWhiteSpace(fullStreamText) ? null : fullStreamText);
            }

            var res = await _gemini.CallGeminiAsync(
                systemPrompt,
                contents,
                emptyTools,
                traceId,
                genCts.Token,
                thinkingBudgetOverride: 0,
                attemptTimeoutOverrideSeconds: 10,
                maxRetriesOverride: 0);
            logs.Add(res.IsSuccess
                ? $"[3] Tổng hợp bằng {res.ModelUsed} (fast mode): {res.LatencyMs} ms • Token: {res.PromptTokens} in + {res.OutputTokens} out = {res.PromptTokens + res.OutputTokens} tokens."
                : $"[3] {res.ModelUsed} thất bại (HTTP {res.StatusCode}, {res.LatencyMs} ms).");

            var textParts = res.Payload?["candidates"]?[0]?["content"]?["parts"]?
                .AsArray()
                .Where(p => p?["thought"]?.GetValue<bool>() != true)
                .Select(p => p?["text"]?.GetValue<string>())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToList();

            string? generated = textParts is { Count: > 0 } ? string.Concat(textParts) : null;

            return (res, generated);
        }

        private static List<KnowledgeChatTurnDto> SanitizeHistory(IReadOnlyList<KnowledgeChatTurnDto>? history)
        {
            var result = new List<KnowledgeChatTurnDto>();
            if (history == null || history.Count == 0) return result;

            // Giữ tối đa 6 lượt gần nhất (3 cặp hỏi-đáp) và nén gọn các câu trả lời cũ để tiết kiệm 60-75% token lịch sử
            const int maxTurns = 6;
            const int maxUserChars = 450;
            const int maxLatestAssistantChars = 900;
            const int maxOlderAssistantChars = 320;

            int start = Math.Max(0, history.Count - maxTurns);
            int lastIndex = history.Count - 1;

            for (int i = start; i < history.Count; i++)
            {
                var turn = history[i];
                if (turn == null || string.IsNullOrWhiteSpace(turn.Content)) continue;

                bool isAssistant = string.Equals(turn.Role, "assistant", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(turn.Role, "model", StringComparison.OrdinalIgnoreCase);
                var role = isAssistant ? "model" : "user";

                int maxChars = !isAssistant
                    ? maxUserChars
                    : (i >= lastIndex - 1 ? maxLatestAssistantChars : maxOlderAssistantChars);

                var content = turn.Content.Trim();
                if (content.Length > maxChars)
                {
                    content = content[..maxChars].TrimEnd() + "…";
                }

                result.Add(new KnowledgeChatTurnDto { Role = role, Content = content });
            }

            return result;
        }

        private static bool IsFollowUpDependentQuery(string query)
        {
            var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length <= 4) return true;

            var norm = NormalizeForIntent(query);
            string[] followUpMarkers =
            {
                "cai do", "cai nay", "loi do", "loi nay", "may do", "buoc ", "chi tiet hon",
                "ro hon", "noi lai", "con gi", "con nua", "tiep theo", "the con", "vay con", "o tren"
            };

            foreach (var m in followUpMarkers)
            {
                if (norm.Contains(m, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        private static bool TryBuildZeroTokenCasualReply(string query, out string reply)
        {
            var norm = NormalizeForIntent(query);
            reply = string.Empty;

            if (norm is "hi" or "hello" or "hey" or "helo" or "alo" or "yo" or
                "chao" or "xin chao" or "chao ban" or "chao bot" or "chao ai" or
                "chao buoi sang" or "chao buoi chieu" or "chao buoi toi")
            {
                reply = "Chào bạn! Mình là **DeskPilot AI** — trợ lý tra cứu Kho Kiến thức IT nội bộ. Bạn cần mình hướng dẫn cấu hình Wi-Fi, VPN, máy in hay xử lý sự cố kỹ thuật nào?";
                return true;
            }

            if (norm is "ban la" or "ban la ai" or "ban la gi" or "ban ten gi" or "ban ten la gi" or
                "bot la ai" or "who are you" or "gioi thieu ve ban" or "ban lam duoc gi" or "ban giup duoc gi")
            {
                reply = "Mình là **DeskPilot AI** — trợ lý kỹ thuật IT của hệ thống DeskPilot. Mình giúp bạn tra cứu nhanh tài liệu SOP nội bộ (Wi-Fi, VPN, máy in, quy định mượn thiết bị) và tự động tìm giải pháp kỹ thuật khi ngoài phạm vi tài liệu. Bạn đang cần hỗ trợ vấn đề gì?";
                return true;
            }

            if (norm.StartsWith("cam on", StringComparison.Ordinal) ||
                norm is "thank" or "thanks" or "thank you" or "tks" or "ty")
            {
                reply = "Không có gì đâu bạn! Nếu trong quá trình thao tác gặp vướng mắc ở bước nào cứ nhắn tiếp cho mình nhé.";
                return true;
            }

            if (norm is "ok" or "oke" or "okay" or "okie" or "duoc roi" or "hieu roi" or "tot lam" or "hay qua")
            {
                reply = "Rất vui vì đã giúp được bạn! Cần tra cứu thêm tài liệu hay xử lý lỗi gì khác bạn cứ nhắn mình nhé.";
                return true;
            }

            if (norm.StartsWith("tam biet", StringComparison.Ordinal) ||
                norm is "bye" or "goodbye" or "hen gap lai")
            {
                reply = "Tạm biệt bạn! Chúc bạn làm việc hiệu quả - khi nào cần hỗ trợ IT cứ mở DeskPilot nhé.";
                return true;
            }

            return false;
        }

        private static string BuildContextualSearchQuery(string trimmedQuery, IReadOnlyList<KnowledgeChatTurnDto> history)
        {
            if (history.Count == 0) return trimmedQuery;

            var words = trimmedQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length > 10) return trimmedQuery;

            // Tìm câu hỏi gần nhất của user (không phải xã giao) để bổ sung ngữ cảnh khi user hỏi nối tiếp ngắn
            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (history[i].Role == "user" && !IsCasualQuery(history[i].Content))
                {
                    var prev = history[i].Content.Length > 180
                        ? history[i].Content[..180]
                        : history[i].Content;
                    return $"{prev} {trimmedQuery}";
                }
            }

            return trimmedQuery;
        }

        private static bool IsRelevantHit(KnowledgeSearchHitDto hit) => RagRelevance.IsRelevantHit(hit);

        private static bool IsCasualQuery(string query)
        {
            var normalized = NormalizeForIntent(query);
            if (string.IsNullOrEmpty(normalized) || normalized.Length > 48)
            {
                return false;
            }

            if (CasualExactPhrases.Contains(normalized))
            {
                return true;
            }

            var wordCount = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            if (wordCount <= 5)
            {
                foreach (var prefix in CasualPrefixes)
                {
                    if (normalized.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static string NormalizeForIntent(string input)
        {
            var ascii = TextChunker.RemoveDiacritics(input);
            if (string.IsNullOrEmpty(ascii)) return string.Empty;

            var sb = new System.Text.StringBuilder(ascii.Length);
            bool prevSpace = true;
            foreach (var ch in ascii)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                    prevSpace = false;
                }
                else if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            return sb.ToString().Trim();
        }

        /// <summary>
        /// Cắt bài viết thành chunk (KHÔNG gọi API). Chunk có ContentHash trùng chunk cũ đã nhúng đúng model
        /// sẽ được kế thừa vector, phần còn lại để trống cho background sync nhúng theo lô.
        /// </summary>
        public static List<KnowledgeChunk> BuildChunks(KnowledgeArticle article, IReadOnlyList<KnowledgeChunk>? previousChunks)
        {
            var pieces = TextChunker.ChunkWithHeadings(article.Content);
            var chunks = new List<KnowledgeChunk>(pieces.Count);

            var reusable = new Dictionary<string, KnowledgeChunk>(StringComparer.Ordinal);
            if (previousChunks != null)
            {
                foreach (var old in previousChunks)
                {
                    if (!string.IsNullOrEmpty(old.ContentHash) && KnowledgeEmbeddingText.HasCurrentEmbedding(old))
                    {
                        reusable.TryAdd(old.ContentHash, old);
                    }
                }
            }

            var now = DateTime.UtcNow;
            for (int i = 0; i < pieces.Count; i++)
            {
                var hash = KnowledgeEmbeddingText.ComputeHash(
                    KnowledgeEmbeddingText.BuildInput(article.Title, article.Tags, pieces[i]));
                reusable.TryGetValue(hash, out var match);

                chunks.Add(new KnowledgeChunk
                {
                    Id = Guid.NewGuid(),
                    ArticleId = article.Id,
                    ChunkIndex = i,
                    Content = pieces[i],
                    ContentHash = hash,
                    EmbeddingJson = match?.EmbeddingJson,
                    EmbeddingModel = match?.EmbeddingModel,
                    CreatedAt = now
                });
            }

            return chunks;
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
            HasEmbeddings = a.Chunks is { Count: > 0 } && a.Chunks.All(KnowledgeEmbeddingText.HasCurrentEmbedding),
            CreatedAt = a.CreatedAt,
            UpdatedAt = a.UpdatedAt
        };
    }
}
