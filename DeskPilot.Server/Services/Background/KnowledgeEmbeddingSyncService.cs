using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Server.Services.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services.Background
{
    /// <summary>
    /// Tiến trình nền tự động 100%:
    /// 1) Nạp nóng In-Memory Hybrid RAG Index ngay khi Server khởi động để câu hỏi đầu tiên phản hồi &lt; 2ms.
    /// 2) Tự động tạo chunk &amp; nhúng bù Vector theo lô (Batch Embedding) cho các tài liệu cũ hoặc tài liệu
    ///    bị hụt mạng/rate-limit trong lúc import hàng loạt 100+ file — có cơ chế chống spam API khi lỗi key/429.
    /// </summary>
    public sealed class KnowledgeEmbeddingSyncService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly KnowledgeSearchIndex _index;
        private readonly ILogger<KnowledgeEmbeddingSyncService> _logger;

        public KnowledgeEmbeddingSyncService(
            IServiceScopeFactory scopeFactory,
            KnowledgeSearchIndex index,
            ILogger<KnowledgeEmbeddingSyncService> logger)
        {
            _scopeFactory = scopeFactory;
            _index = index;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                // Chờ 4 giây để Database Migration & Seeding khởi động xong
                await Task.Delay(TimeSpan.FromSeconds(4), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            await WarmIndexSafeAsync(stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                TimeSpan nextWait = TimeSpan.FromMinutes(10);

                try
                {
                    nextWait = await SyncPendingEmbeddingsBatchAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[KnowledgeSync] Lỗi tạm thời khi đồng bộ Vector chạy ngầm.");
                    nextWait = TimeSpan.FromMinutes(3);
                }

                try
                {
                    await _index.WaitForSyncSignalAsync(nextWait, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }

        private async Task WarmIndexSafeAsync(CancellationToken ct)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await _index.EnsureWarmAsync(db, ct);
                _logger.LogInformation("[KnowledgeSync] In-Memory Hybrid RAG Index đã nạp nóng sẵn sàng.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "[KnowledgeSync] Chưa thể nạp nóng RAG Index ngay lúc khởi động.");
            }
        }

        private async Task<TimeSpan> SyncPendingEmbeddingsBatchAsync(CancellationToken ct)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var gemini = scope.ServiceProvider.GetRequiredService<GeminiHttpClient>();

            if (!gemini.IsEmbeddingConfigured)
            {
                return TimeSpan.FromMinutes(15);
            }

            var currentModel = GeminiHttpClient.EmbeddingModelId;

            // Lấy tối đa 15 tài liệu đang hoạt động chưa có chunk hoặc còn đoạn thiếu Vector / lệch phiên bản EmbeddingModel
            var pendingArticles = await db.KnowledgeArticles
                .Include(a => a.Chunks)
                .Where(a => a.IsActive &&
                            (!a.Chunks.Any() || a.Chunks.Any(c =>
                                c.EmbeddingJson == null ||
                                c.EmbeddingJson == "" ||
                                c.EmbeddingModel != currentModel)))
                .OrderByDescending(a => a.UpdatedAt)
                .Take(15)
                .ToListAsync(ct);

            if (pendingArticles.Count == 0)
            {
                return TimeSpan.FromMinutes(10);
            }

            int syncedArticles = 0;
            int embeddedChunks = 0;

            foreach (var article in pendingArticles)
            {
                ct.ThrowIfCancellationRequested();

                if (article.Chunks.Count == 0)
                {
                    var built = KnowledgeBaseService.BuildChunks(article, previousChunks: null);
                    foreach (var chunk in built)
                    {
                        article.Chunks.Add(chunk);
                        db.KnowledgeChunks.Add(chunk);
                    }
                }

                var missingChunks = article.Chunks
                    .Where(c => !KnowledgeEmbeddingText.HasCurrentEmbedding(c))
                    .OrderBy(c => c.ChunkIndex)
                    .ToList();

                if (missingChunks.Count == 0) continue;

                var textsToEmbed = missingChunks
                    .Select(c => KnowledgeEmbeddingText.BuildInput(article.Title, article.Tags, c.Content))
                    .ToList();

                var (vectors, status) = await gemini.TryBatchGetEmbeddingsAsync(
                    textsToEmbed,
                    ct,
                    GeminiHttpClient.TaskRetrievalDocument);

                // Dừng ngay không spam API nếu key không hợp lệ (401/403)
                if (status is 401 or 403)
                {
                    _logger.LogWarning("[KnowledgeSync] Tạm dừng đồng bộ Vector ngầm 30 phút do API Key bị từ chối ({Status}).", status);
                    return TimeSpan.FromMinutes(30);
                }

                // Giãn nhịp backoff 60 giây nếu chạm giới hạn tốc độ Gemini (429)
                if (status == 429)
                {
                    if (syncedArticles > 0)
                    {
                        await db.SaveChangesAsync(ct);
                        _index.Invalidate();
                        await _index.EnsureWarmAsync(db, ct);
                    }
                    _logger.LogInformation("[KnowledgeSync] Chạm giới hạn 429 sau {Count} bài, tự động chờ 60s rồi nhúng tiếp.", syncedArticles);
                    return TimeSpan.FromSeconds(60);
                }

                bool anyUpdated = false;
                for (int i = 0; i < missingChunks.Count && i < vectors.Count; i++)
                {
                    var vec = vectors[i];
                    if (vec != null && vec.Length == GeminiHttpClient.EmbeddingDimensions)
                    {
                        missingChunks[i].EmbeddingJson = JsonSerializer.Serialize(vec);
                        missingChunks[i].EmbeddingModel = currentModel;
                        if (string.IsNullOrEmpty(missingChunks[i].ContentHash))
                        {
                            missingChunks[i].ContentHash = KnowledgeEmbeddingText.ComputeHash(textsToEmbed[i]);
                        }
                        embeddedChunks++;
                        anyUpdated = true;
                    }
                }

                if (anyUpdated)
                {
                    syncedArticles++;
                }

                // Nhịp nghỉ nhẹ 300ms giữa các bài để tránh burst rate-limit khi đồng bộ hàng trăm tài liệu
                await Task.Delay(TimeSpan.FromMilliseconds(300), ct);
            }

            if (syncedArticles > 0)
            {
                await db.SaveChangesAsync(ct);
                _index.Invalidate();
                await _index.EnsureWarmAsync(db, ct);

                _logger.LogInformation(
                    "[KnowledgeSync] Đã tự động đồng bộ Vector cho {Articles} tài liệu ({Chunks} đoạn).",
                    syncedArticles, embeddedChunks);

                // Nếu lô vừa rồi đầy 15 bài, chạy tiếp lô kế sau 2 giây cho tới khi hết toàn bộ kho
                if (pendingArticles.Count == 15)
                {
                    return TimeSpan.FromSeconds(2);
                }
            }

            return TimeSpan.FromMinutes(10);
        }
    }
}
