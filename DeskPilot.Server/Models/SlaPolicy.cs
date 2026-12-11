using System;
using DeskPilot.Server.Models.Enums;

namespace DeskPilot.Server.Models
{
    public class SlaPolicy
    {
        public int Id { get; set; }
        public TicketPriority Priority { get; set; }
        public int TargetMinutes { get; set; } = 480;
        public int WarningBeforeMinutes { get; set; } = 30;
        public bool AutoEscalate { get; set; } = true;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
