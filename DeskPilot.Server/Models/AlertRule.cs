using System;
using DeskPilot.Server.Models.Enums;

namespace DeskPilot.Server.Models
{
    public class AlertRule
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public AlertMetricType MetricType { get; set; } = AlertMetricType.CpuPercent;
        public double ThresholdValue { get; set; } = 90;
        public int DurationSeconds { get; set; } = 180;
        public int CooldownMinutes { get; set; } = 30;
        public TicketPriority Priority { get; set; } = TicketPriority.High;
        public TicketCategory Category { get; set; } = TicketCategory.Hardware;
        public string? AutoRemediateCommand { get; set; }
        public bool CreateTicketOnTrigger { get; set; } = true;
        public bool SendEmailOnTrigger { get; set; } = true;
        public bool CriticalMachinesOnly { get; set; }
        public bool IsEnabled { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
