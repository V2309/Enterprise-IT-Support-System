using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Shared.DTO;
using Microsoft.EntityFrameworkCore;

namespace DeskPilot.Server.Services.Knowledge
{
    public sealed record RagIndexSearchStats(
        List<KnowledgeSearchHitDto> Hits,
        int ScannedArticles,
        int ScannedChunks,
        double SearchElapsedMs);

    /// <summary>
    /// Singleton thread-safe In-Memory Hot Index cho Hybrid RAG (Okapi BM25 Inverted Index + L2-Normalized SIMD Vectors)
    /// kết hợp LRU Cache cho Vector câu hỏi và tín hiệu đánh thức tiến trình nhúng Vector chạy ngầm.
    /// </summary>
    public sealed class KnowledgeSearchIndex
    {
        private const double Bm25K1 = 1.5;
        private const double Bm25B = 0.75;
        private const int MaxQueryEmbeddingCacheEntries = 256;
        private const int MaxAnswerCacheEntries = 200;
        private static readonly TimeSpan QueryCacheTtl = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan AnswerCacheTtl = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan TavilyAnswerCacheTtl = TimeSpan.FromHours(6);

        private readonly SemaphoreSlim _buildLock = new(1, 1);
        private IndexSnapshot? _snapshot;
        private long _version;

        private readonly ConcurrentDictionary<string, CachedQueryVector> _queryVectorCache = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, CachedRagAnswer> _answerCache = new(StringComparer.Ordinal);
        private readonly Channel<bool> _syncChannel = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        public long Version => Interlocked.Read(ref _version);

        /// <summary>
        /// Đánh dấu dữ liệu thay đổi để lần đọc kế tiếp (hoặc tiến trình nền) nạp lại bản chụp mới nhất.
        /// </summary>
        public void Invalidate()
        {
            Interlocked.Increment(ref _version);
            Volatile.Write(ref _snapshot, null);
            _answerCache.Clear();
        }

        /// <summary>
        /// Báo hiệu cho KnowledgeEmbeddingSyncService chạy ngầm kiểm tra &amp; nhúng bù Vector.
        /// </summary>
        public void NotifySyncNeeded()
        {
            _syncChannel.Writer.TryWrite(true);
        }

        public async Task<bool> WaitForSyncSignalAsync(TimeSpan idleInterval, CancellationToken ct)
        {
            using var timerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timerCts.CancelAfter(idleInterval);
            try
            {
                return await _syncChannel.Reader.WaitToReadAsync(timerCts.Token) &&
                       _syncChannel.Reader.TryRead(out _);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return false;
            }
        }

        /// <summary>
        /// Tra cứu hoặc lưu LRU Cache cho Vector của câu hỏi người dùng (0 ms nếu đã hỏi gần đây).
        /// </summary>
        public bool TryGetCachedQueryVector(string query, out float[]? vector)
        {
            vector = null;
            var key = NormalizeQueryCacheKey(query);
            if (key.Length == 0) return false;

            if (_queryVectorCache.TryGetValue(key, out var entry))
            {
                if (DateTime.UtcNow - entry.CachedAtUtc <= QueryCacheTtl)
                {
                    entry.LastAccessTicks = Environment.TickCount64;
                    vector = entry.Vector;
                    return true;
                }
                _queryVectorCache.TryRemove(key, out _);
            }
            return false;
        }

        public void CacheQueryVector(string query, float[]? vector)
        {
            if (vector == null || vector.Length == 0) return;
            var key = NormalizeQueryCacheKey(query);
            if (key.Length == 0) return;

            if (_queryVectorCache.Count >= MaxQueryEmbeddingCacheEntries)
            {
                var oldest = _queryVectorCache
                    .OrderBy(kv => kv.Value.LastAccessTicks)
                    .Take(32)
                    .Select(kv => kv.Key)
                    .ToList();
                foreach (var k in oldest)
                {
                    _queryVectorCache.TryRemove(k, out _);
                }
            }

            _queryVectorCache[key] = new CachedQueryVector(vector, DateTime.UtcNow)
            {
                LastAccessTicks = Environment.TickCount64
            };
        }

        /// <summary>
        /// Cache câu trả lời FAQ theo phiên bản kho tài liệu (Version): câu hỏi lặp lại tốn 0 token và trả về ~1 ms.
        /// Tự động xóa sạch ngay khi Admin thêm/sửa/xóa tài liệu (Invalidate).
        /// </summary>
        public bool TryGetCachedAnswer(string query, bool isDeepMode, out KnowledgeAskResponseDto? cachedResponse)
        {
            cachedResponse = null;
            var norm = NormalizeQueryCacheKey(query);
            if (norm.Length == 0) return false;

            var key = $"{Version}|{(isDeepMode ? "deep" : "std")}|{norm}";
            if (_answerCache.TryGetValue(key, out var entry))
            {
                if (DateTime.UtcNow - entry.CachedAtUtc <= entry.Ttl)
                {
                    entry.LastAccessTicks = Environment.TickCount64;
                    bool isWeb = entry.Response.PipelineMode?.Contains("Tavily", StringComparison.OrdinalIgnoreCase) == true;
                    cachedResponse = new KnowledgeAskResponseDto
                    {
                        Answer = entry.Response.Answer,
                        ModelUsed = $"{entry.Response.ModelUsed} (Cache • 0 token)",
                        PipelineMode = entry.Response.PipelineMode ?? "Internal RAG",
                        LatencyMs = 1,
                        Citations = entry.Response.Citations.ToList(),
                        PipelineLogs = new List<string>
                        {
                            isWeb
                                ? "[Cache] Câu trả lời Tavily Web trùng khớp trong bộ nhớ đệm (TTL 6h) → phản hồi tức thì (0 Token LLM, 0 Credit Tavily)."
                                : "[Cache] Câu hỏi FAQ trùng khớp trong bộ nhớ đệm phiên bản hiện tại → phản hồi tức thì (0 Prompt Token, 0 Output Token)."
                        }
                    };
                    return true;
                }
                _answerCache.TryRemove(key, out _);
            }

            return false;
        }

        public void CacheAnswer(string query, bool isDeepMode, KnowledgeAskResponseDto response, TimeSpan? customTtl = null)
        {
            if (string.IsNullOrWhiteSpace(response.Answer)) return;
            var norm = NormalizeQueryCacheKey(query);
            if (norm.Length == 0) return;

            if (_answerCache.Count >= MaxAnswerCacheEntries)
            {
                var oldest = _answerCache
                    .OrderBy(kv => kv.Value.LastAccessTicks)
                    .Take(32)
                    .Select(kv => kv.Key)
                    .ToList();
                foreach (var k in oldest)
                {
                    _answerCache.TryRemove(k, out _);
                }
            }

            var ttl = customTtl ?? (response.PipelineMode?.Contains("Tavily", StringComparison.OrdinalIgnoreCase) == true
                ? TavilyAnswerCacheTtl
                : AnswerCacheTtl);

            var key = $"{Version}|{(isDeepMode ? "deep" : "std")}|{norm}";
            _answerCache[key] = new CachedRagAnswer(response, DateTime.UtcNow, ttl)
            {
                LastAccessTicks = Environment.TickCount64
            };
        }

        public async Task EnsureWarmAsync(AppDbContext db, CancellationToken ct = default)
        {
            _ = await GetOrBuildSnapshotAsync(db, ct);
        }

        public async Task<bool> HasAnyEmbeddingsAsync(AppDbContext db, CancellationToken ct = default)
        {
            var snap = await GetOrBuildSnapshotAsync(db, ct);
            return snap.HasAnyEmbeddings;
        }

        /// <summary>
        /// Tìm kiếm siêu tốc trên RAM (Okapi BM25 Inverted Index + Pre-normalized SIMD Dot Product).
        /// </summary>
        public async Task<RagIndexSearchStats> SearchAsync(
            AppDbContext db,
            string query,
            float[]? queryVector,
            int topK = 3,
            double minScore = 0.20,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return new RagIndexSearchStats(new List<KnowledgeSearchHitDto>(), 0, 0, 0);
            }

            var snapshot = await GetOrBuildSnapshotAsync(db, ct);
            if (snapshot.Chunks.Length == 0)
            {
                return new RagIndexSearchStats(new List<KnowledgeSearchHitDto>(), 0, 0, 0);
            }

            var sw = Stopwatch.StartNew();
            var hits = SearchSnapshot(snapshot, query, queryVector, topK, minScore);
            sw.Stop();

            return new RagIndexSearchStats(
                hits,
                snapshot.TotalArticles,
                snapshot.Chunks.Length,
                Math.Round(sw.Elapsed.TotalMilliseconds, 2));
        }

        /// <summary>
        /// Mở rộng ngữ cảnh xung quanh đúng đoạn khớp nhất (ChunkIndex ± 1) trong phạm vi ngân sách ký tự cho phép,
        /// thay vì cắt cứng đầu bài viết (tránh bỏ sót đáp án nằm ở trang cuối của tài liệu dài).
        /// </summary>
        public async Task<string> ExpandChunkWindowAsync(
            AppDbContext db,
            Guid articleId,
            int centerChunkIndex,
            int maxChars,
            string fallbackSnippet,
            CancellationToken ct = default)
        {
            var snapshot = await GetOrBuildSnapshotAsync(db, ct);
            if (!snapshot.ChunkLookup.TryGetValue((articleId, centerChunkIndex), out var centerText))
            {
                return TruncateCleanly(fallbackSnippet, maxChars);
            }

            if (centerText.Length >= maxChars)
            {
                return TruncateCleanly(centerText, maxChars);
            }

            var segments = new List<(int Index, string Text)> { (centerChunkIndex, centerText) };
            int currentChars = centerText.Length;

            // Ưu tiên ghép thêm đoạn kế tiếp (ChunkIndex + 1) vì các bước hướng dẫn thường nối tiếp xuống dưới
            if (snapshot.ChunkLookup.TryGetValue((articleId, centerChunkIndex + 1), out var nextText))
            {
                var dedupNext = StripOverlapWithPrevious(centerText, nextText);
                if (dedupNext.Length > 0 && currentChars + 2 + dedupNext.Length <= maxChars)
                {
                    segments.Add((centerChunkIndex + 1, dedupNext));
                    currentChars += 2 + dedupNext.Length;
                }
            }

            // Nếu vẫn còn dư ngân sách token, ghép thêm đoạn liền trước (ChunkIndex - 1) để đủ tiền đề
            if (centerChunkIndex > 0 &&
                snapshot.ChunkLookup.TryGetValue((articleId, centerChunkIndex - 1), out var prevText))
            {
                if (currentChars + 2 + prevText.Length <= maxChars)
                {
                    var trimmedCenter = StripOverlapWithPrevious(prevText, segments[0].Text);
                    segments[0] = (centerChunkIndex, trimmedCenter.Length > 0 ? trimmedCenter : segments[0].Text);
                    segments.Insert(0, (centerChunkIndex - 1, prevText));
                }
            }

            var combined = string.Join("\n\n", segments.OrderBy(s => s.Index).Select(s => s.Text));
            return TruncateCleanly(combined, maxChars);
        }

        private async Task<IndexSnapshot> GetOrBuildSnapshotAsync(AppDbContext db, CancellationToken ct)
        {
            var current = Volatile.Read(ref _snapshot);
            if (current != null) return current;

            await _buildLock.WaitAsync(ct);
            try
            {
                current = Volatile.Read(ref _snapshot);
                if (current != null) return current;

                var built = await BuildSnapshotFromDbAsync(db, ct);
                Volatile.Write(ref _snapshot, built);
                return built;
            }
            finally
            {
                _buildLock.Release();
            }
        }

        private static async Task<IndexSnapshot> BuildSnapshotFromDbAsync(AppDbContext db, CancellationToken ct)
        {
            // SQL Projection gọn nhẹ: KHÔNG kéo toàn bộ cột Article.Content về RAM
            var rows = await db.KnowledgeChunks
                .AsNoTracking()
                .Where(c => c.Article.IsActive)
                .OrderBy(c => c.ArticleId)
                .ThenBy(c => c.ChunkIndex)
                .Select(c => new
                {
                    c.ArticleId,
                    c.ChunkIndex,
                    c.Content,
                    c.EmbeddingJson,
                    c.EmbeddingModel,
                    c.Article.Title,
                    c.Article.Category,
                    c.Article.Tags
                })
                .ToListAsync(ct);

            if (rows.Count == 0)
            {
                return IndexSnapshot.Empty;
            }

            var chunks = new IndexedChunk[rows.Count];
            var inverted = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            var docFreq = new Dictionary<string, int>(StringComparer.Ordinal);
            var chunkLookup = new Dictionary<(Guid, int), string>(rows.Count);
            var distinctArticles = new HashSet<Guid>();
            bool hasAnyEmbeddings = false;
            long totalDocTokens = 0;

            for (int idx = 0; idx < rows.Count; idx++)
            {
                var r = rows[idx];
                distinctArticles.Add(r.ArticleId);
                chunkLookup[(r.ArticleId, r.ChunkIndex)] = r.Content;

                var currentModel = GeminiHttpClient.EmbeddingModelId;
                var rawVec = string.Equals(r.EmbeddingModel, currentModel, StringComparison.Ordinal)
                    ? TryDeserializeVector(r.EmbeddingJson)
                    : null;
                if (rawVec != null && rawVec.Length != GeminiHttpClient.EmbeddingDimensions)
                {
                    rawVec = null;
                }
                var normVec = TextChunker.NormalizeL2(rawVec);
                if (normVec != null) hasAnyEmbeddings = true;

                var (titleTagFreqs, titleTagLen) = TextChunker.TokenizeWithFrequencies($"{r.Title} {r.Tags}");
                var (bodyFreqs, bodyLen) = TextChunker.TokenizeWithFrequencies(r.Content);
                int docLen = Math.Max(1, bodyLen + titleTagLen);
                totalDocTokens += docLen;

                var uniqueTokensInChunk = new HashSet<string>(bodyFreqs.Keys, StringComparer.Ordinal);
                uniqueTokensInChunk.UnionWith(titleTagFreqs.Keys);

                foreach (var token in uniqueTokensInChunk)
                {
                    if (!inverted.TryGetValue(token, out var postings))
                    {
                        postings = new List<int>();
                        inverted[token] = postings;
                    }
                    postings.Add(idx);
                    docFreq[token] = docFreq.TryGetValue(token, out int df) ? df + 1 : 1;
                }

                chunks[idx] = new IndexedChunk(
                    r.ArticleId,
                    r.ChunkIndex,
                    r.Title,
                    r.Category,
                    r.Content,
                    TextChunker.RemoveDiacritics(r.Title),
                    TextChunker.RemoveDiacritics(r.Content),
                    titleTagFreqs,
                    bodyFreqs,
                    docLen,
                    normVec);
            }

            int n = chunks.Length;
            double avgDocLen = Math.Max(1.0, (double)totalDocTokens / n);
            var idf = new Dictionary<string, double>(docFreq.Count, StringComparer.Ordinal);
            foreach (var (token, df) in docFreq)
            {
                // Okapi BM25 IDF chuẩn, luôn dương (>= 0.05) cả trên tập tài liệu nhỏ lẫn hàng ngàn bài
                idf[token] = Math.Log(1.0 + (n - df + 0.5) / (df + 0.5));
            }

            return new IndexSnapshot(
                distinctArticles.Count,
                hasAnyEmbeddings,
                avgDocLen,
                chunks,
                inverted,
                idf,
                chunkLookup);
        }

        private static List<KnowledgeSearchHitDto> SearchSnapshot(
            IndexSnapshot snapshot,
            string query,
            float[]? queryVector,
            int topK,
            double minScore)
        {
            var queryTokens = TextChunker.Tokenize(query);
            var normalizedQuery = TextChunker.RemoveDiacritics(query).Trim();
            var normQueryVec = TextChunker.NormalizeL2(queryVector);

            // 1. Chỉ tính điểm từ khóa BM25 trên các chunk có chứa ít nhất 1 token của câu hỏi (qua Inverted Index)
            double[]? lexicalScores = null;
            if (queryTokens.Count > 0)
            {
                lexicalScores = new double[snapshot.Chunks.Length];
                var candidateIndices = new HashSet<int>();
                double totalQueryIdf = 0.0;
                var tokenIdfs = new double[queryTokens.Count];

                for (int t = 0; t < queryTokens.Count; t++)
                {
                    var tok = queryTokens[t];
                    if (snapshot.IdfByToken.TryGetValue(tok, out double tokIdf))
                    {
                        tokenIdfs[t] = tokIdf;
                        totalQueryIdf += tokIdf;
                        if (snapshot.InvertedIndex.TryGetValue(tok, out var postings))
                        {
                            foreach (var chunkIdx in postings)
                            {
                                candidateIndices.Add(chunkIdx);
                            }
                        }
                    }
                    else
                    {
                        // Token không có trong kho vẫn tính trọng số cơ sở để tỷ lệ phủ (coverage) phản ánh đúng từ thiếu
                        double unseenIdf = Math.Log(1.0 + (snapshot.Chunks.Length + 0.5) / 0.5);
                        tokenIdfs[t] = unseenIdf;
                        totalQueryIdf += unseenIdf;
                    }
                }

                double maxBm25Denominator = Math.Max(1e-6, totalQueryIdf * (Bm25K1 + 1.0));

                foreach (var idx in candidateIndices)
                {
                    var chunk = snapshot.Chunks[idx];
                    double bm25Raw = 0.0;
                    double matchedIdf = 0.0;
                    double matchedTitleIdf = 0.0;
                    double normLenFactor = Bm25K1 * (1.0 - Bm25B + Bm25B * (chunk.DocLength / snapshot.AvgDocLength));

                    for (int t = 0; t < queryTokens.Count; t++)
                    {
                        var tok = queryTokens[t];
                        double wIdf = tokenIdfs[t];

                        chunk.TitleTagFreqs.TryGetValue(tok, out int tfTitle);
                        chunk.BodyFreqs.TryGetValue(tok, out int tfBody);

                        if (tfTitle == 0 && tfBody == 0) continue;

                        matchedIdf += wIdf;
                        if (tfTitle > 0) matchedTitleIdf += wIdf;

                        // Từ khớp ở Tiêu đề / Tags được nhân hệ số 2.2x trong BM25
                        double weightedTf = tfBody + (2.2 * tfTitle);
                        bm25Raw += wIdf * ((weightedTf * (Bm25K1 + 1.0)) / (weightedTf + normLenFactor));
                    }

                    double bm25Norm = Math.Clamp(bm25Raw / maxBm25Denominator, 0.0, 1.0);
                    double idfCoverage = totalQueryIdf > 0 ? matchedIdf / totalQueryIdf : 0.0;
                    double titleBoost = totalQueryIdf > 0 ? (matchedTitleIdf / totalQueryIdf) * 0.22 : 0.0;
                    double phraseBonus = normalizedQuery.Length >= 4 &&
                        (chunk.NormTitle.Contains(normalizedQuery, StringComparison.Ordinal) ||
                         chunk.NormBody.Contains(normalizedQuery, StringComparison.Ordinal))
                        ? 0.18
                        : 0.0;

                    lexicalScores[idx] = Math.Clamp(
                        (0.45 * bm25Norm) + (0.35 * idfCoverage) + titleBoost + phraseBonus,
                        0.0,
                        1.0);
                }
            }

            // 2. Kết hợp Hybrid (SIMD Vector Dot Product + BM25 Lexical)
            var bestPerArticle = new Dictionary<Guid, KnowledgeSearchHitDto>();

            for (int idx = 0; idx < snapshot.Chunks.Length; idx++)
            {
                var chunk = snapshot.Chunks[idx];
                double kwScore = lexicalScores != null ? lexicalScores[idx] : 0.0;
                double finalScore = kwScore;
                string mode = "Keyword";

                if (normQueryVec != null && chunk.NormalizedVector != null &&
                    chunk.NormalizedVector.Length == normQueryVec.Length)
                {
                    double vecScore = TextChunker.ComputeNormalizedDotProduct(normQueryVec, chunk.NormalizedVector);
                    finalScore = (0.60 * vecScore) + (0.40 * kwScore);

                    // Giữ ưu thế cho khớp mã lỗi / IP / model thiết bị chính xác cao theo BM25
                    if (kwScore >= 0.72)
                    {
                        finalScore = Math.Max(finalScore, kwScore * 0.88);
                    }

                    mode = kwScore > 0.04 ? "Hybrid" : "Vector";
                }

                if (finalScore < minScore) continue;

                double rounded = Math.Round(finalScore, 3);
                if (!bestPerArticle.TryGetValue(chunk.ArticleId, out var existing) || rounded > existing.Score)
                {
                    bestPerArticle[chunk.ArticleId] = new KnowledgeSearchHitDto
                    {
                        ArticleId = chunk.ArticleId,
                        ChunkIndex = chunk.ChunkIndex,
                        Title = chunk.Title,
                        Category = chunk.Category,
                        Snippet = chunk.Content,
                        Score = rounded,
                        MatchMode = mode
                    };
                }
            }

            return bestPerArticle.Values
                .OrderByDescending(h => h.Score)
                .Take(Math.Clamp(topK, 1, 10))
                .ToList();
        }

        private static string StripOverlapWithPrevious(string prevText, string nextText)
        {
            if (string.IsNullOrWhiteSpace(nextText)) return string.Empty;

            // Bỏ dòng nhãn [Mục: ...] bị lặp lại khi ghép 2 chunk liên tiếp cùng mục
            var cleanedNext = nextText.TrimStart();
            if (cleanedNext.StartsWith("[Mục:", StringComparison.Ordinal))
            {
                int nl = cleanedNext.IndexOf('\n');
                if (nl > 0 && nl + 1 < cleanedNext.Length)
                {
                    var headerLine = cleanedNext[..nl];
                    if (prevText.Contains(headerLine, StringComparison.Ordinal))
                    {
                        cleanedNext = cleanedNext[(nl + 1)..].TrimStart();
                    }
                }
            }

            // Cắt phần đuôi overlap (tối đa 140 ký tự cuối của prevText xuất hiện ở đầu cleanedNext)
            int maxProbe = Math.Min(140, Math.Min(prevText.Length, cleanedNext.Length));
            for (int len = maxProbe; len >= 24; len--)
            {
                var tail = prevText.AsSpan(prevText.Length - len);
                if (cleanedNext.AsSpan().StartsWith(tail, StringComparison.Ordinal))
                {
                    return cleanedNext[len..].TrimStart();
                }
            }

            return cleanedNext;
        }

        private static string TruncateCleanly(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= maxChars) return text;
            int cut = text.LastIndexOfAny(new[] { '\n', '.', ' ' }, maxChars - 1, Math.Min(120, maxChars));
            if (cut < maxChars / 2) cut = maxChars;
            return text[..cut].TrimEnd() + "…";
        }

        private static string NormalizeQueryCacheKey(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return string.Empty;
            var unified = TextChunker.RemoveDiacritics(query)
                .Replace("wi-fi", "wifi", StringComparison.Ordinal);
            var tokens = TextChunker.Tokenize(unified);
            return tokens.Count > 0 ? string.Join(' ', tokens) : unified.Trim();
        }

        private static float[]? TryDeserializeVector(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                return JsonSerializer.Deserialize<float[]>(json);
            }
            catch
            {
                return null;
            }
        }

        private sealed record CachedQueryVector(float[] Vector, DateTime CachedAtUtc)
        {
            public long LastAccessTicks;
        }

        private sealed record CachedRagAnswer(KnowledgeAskResponseDto Response, DateTime CachedAtUtc, TimeSpan Ttl)
        {
            public long LastAccessTicks;
        }

        private sealed record IndexedChunk(
            Guid ArticleId,
            int ChunkIndex,
            string Title,
            string Category,
            string Content,
            string NormTitle,
            string NormBody,
            Dictionary<string, int> TitleTagFreqs,
            Dictionary<string, int> BodyFreqs,
            int DocLength,
            float[]? NormalizedVector);

        private sealed record IndexSnapshot(
            int TotalArticles,
            bool HasAnyEmbeddings,
            double AvgDocLength,
            IndexedChunk[] Chunks,
            Dictionary<string, List<int>> InvertedIndex,
            Dictionary<string, double> IdfByToken,
            Dictionary<(Guid, int), string> ChunkLookup)
        {
            public static readonly IndexSnapshot Empty = new(
                0,
                false,
                1.0,
                Array.Empty<IndexedChunk>(),
                new Dictionary<string, List<int>>(StringComparer.Ordinal),
                new Dictionary<string, double>(StringComparer.Ordinal),
                new Dictionary<(Guid, int), string>());
        }
    }
}
