using System;

namespace DeskPilot.Server.Models
{
    public class AlertEvent
    {
        public long Id { get; set; }
        public Guid? RuleId { get; set; }
        public string RuleName { get; set; } = string.Empty;
        public string EventType { get; set; } = string.Empty;
        public string Severity { get; set; } = "High";
        public string MachineName { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? ActionTaken { get; set; }
        public int? RelatedTicketId { get; set; }
        public bool EmailSent { get; set; }
        public string? EmailError { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
