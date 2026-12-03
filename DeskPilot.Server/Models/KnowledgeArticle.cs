using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace DeskPilot.Server.Models
{
    public class KnowledgeArticle
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required]
        [MaxLength(50)]
        public string Category { get; set; } = "General";

        [MaxLength(300)]
        public string Tags { get; set; } = string.Empty;

        [Required]
        public string Content { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Author { get; set; } = "IT Admin";

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        public List<KnowledgeChunk> Chunks { get; set; } = new();
    }
}
