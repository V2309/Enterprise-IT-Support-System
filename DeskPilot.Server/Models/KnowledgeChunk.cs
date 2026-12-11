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
        /// JSON-serialized float[] embedding vector (nullable khi chưa nhúng — vẫn tìm được bằng keyword).
        /// </summary>
        public string? EmbeddingJson { get; set; }

        /// <summary>
        /// Phiên bản embedding đã tạo vector này, dạng "{model}@{dimensions}" (vd: "gemini-embedding-001@768").
        /// Vector có phiên bản khác cấu hình hiện tại bị bỏ qua khi tìm kiếm và được background sync nhúng lại.
        /// </summary>
        [MaxLength(80)]
        public string? EmbeddingModel { get; set; }

        /// <summary>
        /// SHA-256 của văn bản đã đưa vào embedding (tiêu đề + tags + nội dung chunk) để tái sử dụng vector khi sửa bài.
        /// </summary>
        [MaxLength(64)]
        public string? ContentHash { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
