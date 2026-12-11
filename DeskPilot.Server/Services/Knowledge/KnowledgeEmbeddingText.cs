using System;
using System.Security.Cryptography;
using System.Text;
using DeskPilot.Server.Models;
using DeskPilot.Server.Services.Agent;

namespace DeskPilot.Server.Services.Knowledge
{
    /// <summary>
    /// Quy ước dựng văn bản đưa vào embedding + băm nội dung để tái sử dụng vector, và kiểm tra phiên bản vector.
    /// </summary>
    public static class KnowledgeEmbeddingText
    {
        public static string BuildInput(string title, string? tags, string chunkContent)
            => $"{title}\n{tags ?? string.Empty}\n{chunkContent}";

        public static string ComputeHash(string embeddingInput)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(embeddingInput));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        /// <summary>Chunk đã có vector đúng model + số chiều đang cấu hình hay chưa.</summary>
        public static bool HasCurrentEmbedding(KnowledgeChunk chunk)
            => !string.IsNullOrEmpty(chunk.EmbeddingJson) &&
               string.Equals(chunk.EmbeddingModel, GeminiHttpClient.EmbeddingModelId, StringComparison.Ordinal);
    }
}
