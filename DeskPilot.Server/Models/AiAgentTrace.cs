using System;
using System.ComponentModel.DataAnnotations;

namespace DeskPilot.Server.Models
{
    public class AiAgentTrace
    {
        public int Id { get; set; }

        [MaxLength(32)]
        public string TraceId { get; set; } = string.Empty;

        [MaxLength(64)]
        public string AgentName { get; set; } = string.Empty;

        [MaxLength(100)]
        public string Actor { get; set; } = string.Empty;

        [MaxLength(64)]
        public string ModelUsed { get; set; } = string.Empty;

        public int PromptTokens { get; set; }
        public int OutputTokens { get; set; }
        public long LatencyMs { get; set; }
        public int ToolCallsCount { get; set; }
        public bool IsSuccess { get; set; }

        [MaxLength(500)]
        public string? ErrorMessage { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
