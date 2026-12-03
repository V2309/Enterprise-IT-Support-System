using System;
using System.ComponentModel.DataAnnotations;

namespace DeskPilot.Server.Models
{
    public class AiMemoryNote
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public string ScopeKey { get; set; } = string.Empty;

        [MaxLength(64)]
        public string Category { get; set; } = string.Empty;

        [MaxLength(1000)]
        public string Content { get; set; } = string.Empty;

        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
