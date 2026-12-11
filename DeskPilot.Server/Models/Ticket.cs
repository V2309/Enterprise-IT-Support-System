using System;
using DeskPilot.Server.Models.Enums;

namespace DeskPilot.Server.Models
{
    public class Ticket
    {
        public int Id { get; set; }
        public string MachineName { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public TicketStatus Status { get; set; } = TicketStatus.Open;
        public TicketPriority Priority { get; set; } = TicketPriority.Medium;
        public TicketCategory Category { get; set; } = TicketCategory.Software;
        public string TriageSource { get; set; } = "Rule";
        public bool IsRead { get; set; }
        public Guid? AssignedToUserId { get; set; }
        public User? AssignedToUser { get; set; }
        public string? AssignedToName { get; set; }
        public Guid? ResolvedByUserId { get; set; }
        public User? ResolvedByUser { get; set; }
        public string? ResolvedByName { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? FirstResponseAt { get; set; }
        public DateTime? SlaDueAt { get; set; }
        public DateTime? SlaWarningSentAt { get; set; }
        public bool IsEscalated { get; set; }
        public DateTime? EscalatedAt { get; set; }
        public Guid? EscalatedToUserId { get; set; }
        public User? EscalatedToUser { get; set; }
        public string? EscalatedToName { get; set; }
        public DateTime? ResolvedAt { get; set; }

        // Đánh giá hài lòng sau hỗ trợ (CSAT 1–5 sao)
        public int? SatisfactionRating { get; set; }
        public string? SatisfactionComment { get; set; }
        public string? SatisfactionTarget { get; set; }
        public DateTime? RatedAt { get; set; }
    }
}
