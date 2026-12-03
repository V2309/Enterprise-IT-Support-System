using System;
using System.ComponentModel.DataAnnotations;

namespace DeskPilot.Server.Models
{
    public class AiIdempotencyRecord
    {
        public int Id { get; set; }

        [MaxLength(100)]
        public string IdempotencyKey { get; set; } = string.Empty;

        [MaxLength(64)]
        public string ActionType { get; set; } = string.Empty;

        public bool IsSuccess { get; set; }

        [MaxLength(500)]
        public string Message { get; set; } = string.Empty;

        public DateTime ExpiresAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
