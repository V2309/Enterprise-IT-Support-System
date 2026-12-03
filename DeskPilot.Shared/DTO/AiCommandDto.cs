using System.Collections.Generic;

namespace DeskPilot.Shared.DTO
{
    public class AdminAiQueryRequest
    {
        public string Prompt { get; set; } = string.Empty;
    }

    public class AdminAiQueryResponse
    {
        public bool IsSuccess { get; set; }
        public string Reply { get; set; } = string.Empty;
        public string? ErrorMessage { get; set; }
        public List<AdminAiPendingAction> PendingActions { get; set; } = new();
    }

    public class AdminAiPendingAction
    {
        public string IdempotencyKey { get; set; } = System.Guid.NewGuid().ToString("N");
        public string ActionType { get; set; } = string.Empty; // ExecuteCommand | ResolveTicket | CreateMaintenance
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string? TargetMachine { get; set; }
        public List<string> TargetMachines { get; set; } = new();
        public string? CommandName { get; set; }
        public int? TicketId { get; set; }
        public string? MaintenanceTitle { get; set; }
        public string? DeviceName { get; set; }
        public string? Department { get; set; }
        public string? MaintenanceType { get; set; }
        public int ScheduledDaysFromNow { get; set; } = 1;
        public string? AssignedTo { get; set; }
    }

    public class AdminAiExecuteActionResult
    {
        public bool IsSuccess { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class AiAgentTraceDto
    {
        public int Id { get; set; }
        public string TraceId { get; set; } = string.Empty;
        public string AgentName { get; set; } = string.Empty;
        public string Actor { get; set; } = string.Empty;
        public string ModelUsed { get; set; } = string.Empty;
        public int PromptTokens { get; set; }
        public int OutputTokens { get; set; }
        public long LatencyMs { get; set; }
        public int ToolCallsCount { get; set; }
        public bool IsSuccess { get; set; }
        public string? ErrorMessage { get; set; }
        public System.DateTime CreatedAt { get; set; }

        public int TotalTokens => PromptTokens + OutputTokens;
        public string CreatedAtFormatted => CreatedAt.ToLocalTime().ToString("HH:mm:ss dd/MM");
        public string StatusBadge => IsSuccess ? "OK" : "Lỗi";
    }

    public class AiMemoryNoteDto
    {
        public int Id { get; set; }
        public string ScopeKey { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public System.DateTime UpdatedAt { get; set; }
    }
}
