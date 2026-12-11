using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskPilot.Shared.DTO
{
    public static class TicketPriorityLevels
    {
        public const string Critical = "Critical";
        public const string High = "High";
        public const string Medium = "Medium";
        public const string Low = "Low";

        public static readonly IReadOnlyList<string> All = new[] { Critical, High, Medium, Low };

        public static string GetDisplayName(string? priority) => (priority ?? Medium).Trim().ToLowerInvariant() switch
        {
            "critical" => "Khẩn cấp",
            "high" => "Cao",
            "low" => "Thấp",
            _ => "Trung bình"
        };

        public static int GetSortWeight(string? priority) => (priority ?? Medium).Trim().ToLowerInvariant() switch
        {
            "critical" => 0,
            "high" => 1,
            "medium" => 2,
            "low" => 3,
            _ => 2
        };
    }

    public static class TicketCategories
    {
        public const string Network = "Network";
        public const string Printer = "Printer";
        public const string Hardware = "Hardware";
        public const string Software = "Software";

        public static readonly IReadOnlyList<string> All = new[] { Network, Printer, Hardware, Software };

        public static string GetDisplayName(string? category) => (category ?? Software).Trim().ToLowerInvariant() switch
        {
            "network" => "Mạng / VPN",
            "printer" => "Máy in",
            "hardware" => "Phần cứng",
            _ => "Phần mềm"
        };

        public static List<string> SanitizeList(IEnumerable<string>? categories)
        {
            if (categories == null) return new List<string>();
            var valid = new HashSet<string>(All, StringComparer.OrdinalIgnoreCase);
            return categories
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Select(c => c.Trim())
                .Select(c => All.FirstOrDefault(a => a.Equals(c, StringComparison.OrdinalIgnoreCase)))
                .Where(c => c != null && valid.Contains(c))
                .Select(c => c!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public static class NotificationEventTypes
    {
        public const string CriticalAlert = "CriticalAlert";
        public const string MachineOffline = "MachineOffline";
        public const string SlaWarning = "SlaWarning";
        public const string SlaBreach = "SlaBreach";
        public const string BorrowDueSoon = "BorrowDueSoon";
        public const string BorrowOverdue = "BorrowOverdue";
        public const string AutoRemediation = "AutoRemediation";

        public static readonly IReadOnlyList<string> All = new[]
        {
            CriticalAlert,
            MachineOffline,
            SlaWarning,
            SlaBreach,
            BorrowDueSoon,
            BorrowOverdue,
            AutoRemediation
        };
    }

    public class UpdateTicketTriageRequest
    {
        public string Priority { get; set; } = TicketPriorityLevels.Medium;
        public string Category { get; set; } = TicketCategories.Software;
        public bool RecalculateSla { get; set; } = true;
    }

    public class SetMachineCriticalRequest
    {
        public bool IsCritical { get; set; }
    }

    public class SlaPolicyDto
    {
        public int Id { get; set; }
        public string Priority { get; set; } = TicketPriorityLevels.Medium;
        public int TargetMinutes { get; set; } = 480;
        public int WarningBeforeMinutes { get; set; } = 30;
        public bool AutoEscalate { get; set; } = true;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public string PriorityDisplay => TicketPriorityLevels.GetDisplayName(Priority);
        public string TargetDisplay => TargetMinutes >= 60 && TargetMinutes % 60 == 0
            ? $"{TargetMinutes / 60} giờ"
            : $"{TargetMinutes} phút";
    }

    public class UpdateSlaPoliciesRequest
    {
        public List<SlaPolicyDto> Policies { get; set; } = new();
    }

    public class AlertRuleDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string MetricType { get; set; } = "CpuPercent"; // CpuPercent, RamPercent, DiskPercent, SpoolerStopped, MachineOffline
        public double ThresholdValue { get; set; } = 90;
        public int DurationSeconds { get; set; } = 180;
        public int CooldownMinutes { get; set; } = 30;
        public string Priority { get; set; } = TicketPriorityLevels.High;
        public string Category { get; set; } = TicketCategories.Hardware;
        public string? AutoRemediateCommand { get; set; } // ClearTempFiles, RestartSpooler, FlushDns, or null
        public bool CreateTicketOnTrigger { get; set; } = true;
        public bool SendEmailOnTrigger { get; set; } = true;
        public bool CriticalMachinesOnly { get; set; }
        public bool IsEnabled { get; set; } = true;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public string MetricDisplay => MetricType switch
        {
            "CpuPercent" => $"CPU > {ThresholdValue:0}%",
            "RamPercent" => $"RAM > {ThresholdValue:0}%",
            "DiskPercent" => $"Ổ đĩa > {ThresholdValue:0}%",
            "SpoolerStopped" => "Print Spooler dừng",
            "MachineOffline" => "Máy Offline",
            _ => MetricType
        };

        public string DurationDisplay => DurationSeconds >= 60 && DurationSeconds % 60 == 0
            ? $"{DurationSeconds / 60} phút"
            : $"{DurationSeconds} giây";

        public string ActionSummary
        {
            get
            {
                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(AutoRemediateCommand))
                    parts.Add($"Tự chạy {AutoRemediateCommand}");
                if (CreateTicketOnTrigger)
                    parts.Add("Tạo Ticket");
                if (SendEmailOnTrigger)
                    parts.Add("Gửi Email");
                return parts.Count > 0 ? string.Join(" + ", parts) : "Chỉ ghi log";
            }
        }

        public string PriorityDisplay => TicketPriorityLevels.GetDisplayName(Priority);
        public string CategoryDisplay => TicketCategories.GetDisplayName(Category);
        public string StatusDisplay => IsEnabled ? "Đang bật" : "Đang tắt";
    }

    public class AlertRuleUpsertRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string MetricType { get; set; } = "CpuPercent";
        public double ThresholdValue { get; set; } = 90;
        public int DurationSeconds { get; set; } = 180;
        public int CooldownMinutes { get; set; } = 30;
        public string Priority { get; set; } = TicketPriorityLevels.High;
        public string Category { get; set; } = TicketCategories.Hardware;
        public string? AutoRemediateCommand { get; set; }
        public bool CreateTicketOnTrigger { get; set; } = true;
        public bool SendEmailOnTrigger { get; set; } = true;
        public bool CriticalMachinesOnly { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

    public class AlertEventDto
    {
        public long Id { get; set; }
        public Guid? RuleId { get; set; }
        public string RuleName { get; set; } = string.Empty;
        public string EventType { get; set; } = string.Empty;
        public string Severity { get; set; } = TicketPriorityLevels.High;
        public string MachineName { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string? ActionTaken { get; set; }
        public int? RelatedTicketId { get; set; }
        public bool EmailSent { get; set; }
        public string? EmailError { get; set; }

        private DateTime _createdAt = DateTime.UtcNow;
        public DateTime CreatedAt
        {
            get => _createdAt.Kind == DateTimeKind.Utc ? _createdAt.ToLocalTime() : _createdAt;
            set => _createdAt = value;
        }

        public string CreatedAtDisplay => CreatedAt.ToString("dd/MM HH:mm:ss");
        public string SeverityDisplay => TicketPriorityLevels.GetDisplayName(Severity);
        public string EmailStatusDisplay => EmailSent
            ? "Đã gửi Email"
            : (!string.IsNullOrWhiteSpace(EmailError) ? "Lỗi gửi Email" : "Không gửi");
        public string TicketRefDisplay => RelatedTicketId.HasValue ? $"#{RelatedTicketId.Value}" : "—";
    }

    public class EmailNotificationConfigDto
    {
        public bool IsEnabled { get; set; }
        public string SmtpHost { get; set; } = string.Empty;
        public int SmtpPort { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty; // Khi GET sẽ trả về rỗng + HasPassword = true nếu đã lưu
        public bool HasPassword { get; set; }
        public string FromAddress { get; set; } = string.Empty;
        public string FromName { get; set; } = "DeskPilot IT Alerts";
        public string Recipients { get; set; } = string.Empty; // Ngăn cách bằng dấu phẩy hoặc chấm phẩy
        public bool NotifyBorrowerOnLoanDue { get; set; } = true;
        public bool UsingFallbackConfig { get; set; }
        public List<string> SubscribedEvents { get; set; } = new(NotificationEventTypes.All);
        public DateTime? UpdatedAtUtc { get; set; }
    }

    public class TestEmailRequest
    {
        public string? TargetEmail { get; set; }
    }

    public class TestEmailResultDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}
