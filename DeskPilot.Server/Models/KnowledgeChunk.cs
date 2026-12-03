using System;
using System.ComponentModel.DataAnnotations;

namespace DeskPilot.Server.Models
{
    public class KnowledgeChunk
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid ArticleId { get; set; }
        public KnowledgeArticle Article { get; set; } = null!;

        public int ChunkIndex { get; set; }

        [Required]
        public string Content { get; set; } = string.Empty;

        /// <summary>
        /// JSON-serialized float[] embedding vector from Gemini Embedding API (nullable when keyword-only fallback is used).
        /// </summary>
        public string? EmbeddingJson { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
