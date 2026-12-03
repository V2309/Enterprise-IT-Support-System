using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Shared.DTO;
using Microsoft.EntityFrameworkCore;

namespace DeskPilot.Server.Services.Agent
{
    public interface IAiPersistenceService
    {
        Task<AdminAiExecuteActionResult?> TryGetIdempotencyResultAsync(string key, CancellationToken ct = default);
        Task SaveIdempotencyResultAsync(string key, string actionType, AdminAiExecuteActionResult result, TimeSpan ttl, CancellationToken ct = default);
        Task SaveTraceAsync(AiAgentTraceDto trace, CancellationToken ct = default);
        Task<List<AiAgentTraceDto>> GetRecentTracesAsync(int count = 30, CancellationToken ct = default);
        Task<List<AiMemoryNoteDto>> GetRelevantMemoriesAsync(string scopeKey, int limit = 5, CancellationToken ct = default);
        Task UpsertMemoryNoteAsync(string scopeKey, string category, string content, CancellationToken ct = default);
    }

    public class AiPersistenceService : IAiPersistenceService
    {
        private readonly AppDbContext _db;

        public AiPersistenceService(AppDbContext db)
        {
            _db = db;
        }

        public async Task<AdminAiExecuteActionResult?> TryGetIdempotencyResultAsync(string key, CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            var record = await _db.AiIdempotencyRecords
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.IdempotencyKey == key && x.ExpiresAt > now, ct);

            if (record == null) return null;

            return new AdminAiExecuteActionResult
            {
                IsSuccess = record.IsSuccess,
                Message = record.Message
            };
        }

        public async Task SaveIdempotencyResultAsync(
            string key,
            string actionType,
            AdminAiExecuteActionResult result,
            TimeSpan ttl,
            CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            var expired = await _db.AiIdempotencyRecords
                .Where(x => x.ExpiresAt <= now)
                .Take(50)
                .ToListAsync(ct);
            if (expired.Count > 0)
            {
                _db.AiIdempotencyRecords.RemoveRange(expired);
            }

            var existing = await _db.AiIdempotencyRecords
                .FirstOrDefaultAsync(x => x.IdempotencyKey == key, ct);

            var msg = result.Message.Length > 500 ? result.Message[..500] : result.Message;

            if (existing == null)
            {
                _db.AiIdempotencyRecords.Add(new AiIdempotencyRecord
                {
                    IdempotencyKey = key,
                    ActionType = actionType,
                    IsSuccess = result.IsSuccess,
                    Message = msg,
                    ExpiresAt = now.Add(ttl),
                    CreatedAt = now
                });
            }
            else
            {
                existing.IsSuccess = result.IsSuccess;
                existing.Message = msg;
                existing.ExpiresAt = now.Add(ttl);
            }

            await _db.SaveChangesAsync(ct);
        }

        public async Task SaveTraceAsync(AiAgentTraceDto trace, CancellationToken ct = default)
        {
            var entity = new AiAgentTrace
            {
                TraceId = trace.TraceId.Length > 32 ? trace.TraceId[..32] : trace.TraceId,
                AgentName = trace.AgentName.Length > 64 ? trace.AgentName[..64] : trace.AgentName,
                Actor = trace.Actor.Length > 100 ? trace.Actor[..100] : trace.Actor,
                ModelUsed = trace.ModelUsed.Length > 64 ? trace.ModelUsed[..64] : trace.ModelUsed,
                PromptTokens = trace.PromptTokens,
                OutputTokens = trace.OutputTokens,
                LatencyMs = trace.LatencyMs,
                ToolCallsCount = trace.ToolCallsCount,
                IsSuccess = trace.IsSuccess,
                ErrorMessage = trace.ErrorMessage != null && trace.ErrorMessage.Length > 500
                    ? trace.ErrorMessage[..500]
                    : trace.ErrorMessage,
                CreatedAt = trace.CreatedAt == default ? DateTime.UtcNow : trace.CreatedAt
            };

            _db.AiAgentTraces.Add(entity);
            await _db.SaveChangesAsync(ct);
        }

        public async Task<List<AiAgentTraceDto>> GetRecentTracesAsync(int count = 30, CancellationToken ct = default)
        {
            var clamped = Math.Clamp(count, 1, 100);
            return await _db.AiAgentTraces
                .AsNoTracking()
                .OrderByDescending(x => x.CreatedAt)
                .Take(clamped)
                .Select(x => new AiAgentTraceDto
                {
                    Id = x.Id,
                    TraceId = x.TraceId,
                    AgentName = x.AgentName,
                    Actor = x.Actor,
                    ModelUsed = x.ModelUsed,
                    PromptTokens = x.PromptTokens,
                    OutputTokens = x.OutputTokens,
                    LatencyMs = x.LatencyMs,
                    ToolCallsCount = x.ToolCallsCount,
                    IsSuccess = x.IsSuccess,
                    ErrorMessage = x.ErrorMessage,
                    CreatedAt = x.CreatedAt
                })
                .ToListAsync(ct);
        }

        public async Task<List<AiMemoryNoteDto>> GetRelevantMemoriesAsync(string scopeKey, int limit = 5, CancellationToken ct = default)
        {
            var clamped = Math.Clamp(limit, 1, 20);
            var normalizedScope = string.IsNullOrWhiteSpace(scopeKey) ? "global" : scopeKey.Trim();

            var query = _db.AiMemoryNotes.AsNoTracking();
            if (!string.Equals(normalizedScope, "all", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.ScopeKey == normalizedScope || x.ScopeKey == "global");
            }

            return await query
                .OrderByDescending(x => x.ScopeKey == normalizedScope)
                .ThenByDescending(x => x.UpdatedAt)
                .Take(clamped)
                .Select(x => new AiMemoryNoteDto
                {
                    Id = x.Id,
                    ScopeKey = x.ScopeKey,
                    Category = x.Category,
                    Content = x.Content,
                    UpdatedAt = x.UpdatedAt
                })
                .ToListAsync(ct);
        }

        public async Task UpsertMemoryNoteAsync(string scopeKey, string category, string content, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(content)) return;

            var normalizedScope = string.IsNullOrWhiteSpace(scopeKey) ? "global" : scopeKey.Trim();
            if (normalizedScope.Length > 100) normalizedScope = normalizedScope[..100];

            var normalizedCategory = string.IsNullOrWhiteSpace(category) ? "note" : category.Trim();
            if (normalizedCategory.Length > 64) normalizedCategory = normalizedCategory[..64];

            var trimmedContent = content.Trim();
            if (trimmedContent.Length > 1000) trimmedContent = trimmedContent[..1000];

            var now = DateTime.UtcNow;
            var existing = await _db.AiMemoryNotes
                .FirstOrDefaultAsync(x => x.ScopeKey == normalizedScope && x.Content == trimmedContent, ct);

            if (existing != null)
            {
                existing.Category = normalizedCategory;
                existing.UpdatedAt = now;
            }
            else
            {
                _db.AiMemoryNotes.Add(new AiMemoryNote
                {
                    ScopeKey = normalizedScope,
                    Category = normalizedCategory,
                    Content = trimmedContent,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }

            await _db.SaveChangesAsync(ct);
        }
    }
}
