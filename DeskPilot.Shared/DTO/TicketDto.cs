using System;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Shared
{
    // Bảng lưu trữ thông tin phiếu yêu cầu hỗ trợ kỹ thuật gửi từ Client
    public class TicketDto
    {
        public int Id { get; set; }                             // Mã phiếu tự tăng (Primary Key)
        public string MachineName { get; set; } = string.Empty; // Máy gửi yêu cầu
        public string UserName { get; set; } = string.Empty;    // Nhân viên báo sự cố
        public string Description { get; set; } = string.Empty; // Nội dung chi tiết lỗi
        public string Status { get; set; } = "Open";            // Trạng thái: Open, InProgress, Resolved
        public bool IsRead { get; set; }                        // Đã đọc thông báo hay chưa

        // Phân loại & Mức độ ưu tiên & SLA (Feature #63)
        public string Priority { get; set; } = TicketPriorityLevels.Medium;  // Critical, High, Medium, Low
        public string Category { get; set; } = TicketCategories.Software;    // Network, Printer, Hardware, Software
        public string TriageSource { get; set; } = "Rule";                   // Rule, AI, Manual, System

        public Guid? AssignedToUserId { get; set; }             // ID kỹ thuật viên được gán xử lý
        public string? AssignedToName { get; set; }             // Tên hiển thị người được gán
        public Guid? ResolvedByUserId { get; set; }             // ID kỹ thuật viên hoàn tất ticket
        public string? ResolvedByName { get; set; }             // Tên hiển thị người hoàn tất

        private DateTime? _firstResponseAt;
        public DateTime? FirstResponseAt
        {
            get => _firstResponseAt.HasValue && _firstResponseAt.Value.Kind == DateTimeKind.Utc ? _firstResponseAt.Value.ToLocalTime() : _firstResponseAt;
            set => _firstResponseAt = value;
        }

        private DateTime? _slaDueAt;
        public DateTime? SlaDueAt
        {
            get => _slaDueAt.HasValue && _slaDueAt.Value.Kind == DateTimeKind.Utc ? _slaDueAt.Value.ToLocalTime() : _slaDueAt;
            set => _slaDueAt = value;
        }

        private DateTime? _slaWarningSentAt;
        public DateTime? SlaWarningSentAt
        {
            get => _slaWarningSentAt.HasValue && _slaWarningSentAt.Value.Kind == DateTimeKind.Utc ? _slaWarningSentAt.Value.ToLocalTime() : _slaWarningSentAt;
            set => _slaWarningSentAt = value;
        }

        public bool IsEscalated { get; set; }
        public Guid? EscalatedToUserId { get; set; }
        public string? EscalatedToName { get; set; }

        private DateTime? _escalatedAt;
        public DateTime? EscalatedAt
        {
            get => _escalatedAt.HasValue && _escalatedAt.Value.Kind == DateTimeKind.Utc ? _escalatedAt.Value.ToLocalTime() : _escalatedAt;
            set => _escalatedAt = value;
        }

        private DateTime? _resolvedAt;
        public DateTime? ResolvedAt
        {
            get => _resolvedAt.HasValue && _resolvedAt.Value.Kind == DateTimeKind.Utc ? _resolvedAt.Value.ToLocalTime() : _resolvedAt;
            set => _resolvedAt = value;
        }

        // Đánh giá mức độ hài lòng sau hỗ trợ (CSAT 1–5 sao)
        public int? SatisfactionRating { get; set; }            // 1..5 sao (null nếu chưa đánh giá)
        public string? SatisfactionComment { get; set; }        // Góp ý ngắn của nhân viên
        public string? SatisfactionTarget { get; set; }         // "IT", "AI", hoặc "Both"

        private DateTime? _ratedAt;
        public DateTime? RatedAt
        {
            get => _ratedAt.HasValue && _ratedAt.Value.Kind == DateTimeKind.Utc ? _ratedAt.Value.ToLocalTime() : _ratedAt;
            set => _ratedAt = value;
        }

        public string PriorityDisplay => TicketPriorityLevels.GetDisplayName(Priority);
        public string CategoryDisplay => TicketCategories.GetDisplayName(Category);

        public string PriorityBgColor => (Priority ?? "Medium").ToLowerInvariant() switch
        {
            "critical" => "#FEE2E2",
            "high" => "#FFEDD5",
            "low" => "#F1F5F9",
            _ => "#EFF6FF"
        };

        public string PriorityFgColor => (Priority ?? "Medium").ToLowerInvariant() switch
        {
            "critical" => "#B91C1C",
            "high" => "#C2410C",
            "low" => "#475569",
            _ => "#1D4ED8"
        };

        public bool IsSlaBreached =>
            Status != "Resolved" && SlaDueAt.HasValue && DateTime.Now > SlaDueAt.Value;

        public bool IsSlaWarning =>
            Status != "Resolved" && !IsSlaBreached && SlaDueAt.HasValue &&
            (SlaWarningSentAt.HasValue || (SlaDueAt.Value - DateTime.Now).TotalMinutes <= 30);

        public string SlaStatusDisplay
        {
            get
            {
                if (Status == "Resolved")
                {
                    if (SlaDueAt.HasValue && ResolvedAt.HasValue && ResolvedAt.Value > SlaDueAt.Value)
                        return "Hoàn tất (Trễ SLA)";
                    return "Đạt SLA";
                }

                if (!SlaDueAt.HasValue) return "Chưa đặt SLA";

                var remaining = SlaDueAt.Value - DateTime.Now;
                if (remaining.TotalSeconds < 0)
                {
                    var overdue = remaining.Duration();
                    var text = overdue.TotalHours >= 1
                        ? $"{(int)overdue.TotalHours}g {overdue.Minutes}p"
                        : $"{Math.Max(1, (int)overdue.TotalMinutes)}p";
                    return $"Quá hạn {text}";
                }

                if (remaining.TotalHours >= 24)
                    return $"Còn {(int)remaining.TotalDays}n {remaining.Hours}g";
                if (remaining.TotalHours >= 1)
                    return $"Còn {(int)remaining.TotalHours}g {remaining.Minutes}p";
                return $"Còn {Math.Max(1, (int)remaining.TotalMinutes)}p";
            }
        }

        public string SlaStatusBgColor => IsSlaBreached
            ? "#FEE2E2"
            : (IsSlaWarning ? "#FEF3C7" : (Status == "Resolved" ? "#ECFDF5" : "#F0FDF4"));

        public string SlaStatusFgColor => IsSlaBreached
            ? "#B91C1C"
            : (IsSlaWarning ? "#B45309" : (Status == "Resolved" ? "#059669" : "#15803D"));

        public string SlaDueDisplay => SlaDueAt.HasValue ? SlaDueAt.Value.ToString("dd/MM HH:mm") : "—";
        public string FirstResponseDisplay => FirstResponseAt.HasValue ? FirstResponseAt.Value.ToString("dd/MM HH:mm") : "Chưa phản hồi";
        public string EscalationDisplay => IsEscalated
            ? $"Đã leo thang → {EscalatedToName ?? "Trưởng nhóm"}"
            : string.Empty;

        public string RatingStarsDisplay => SatisfactionRating is >= 1 and <= 5
            ? new string('★', SatisfactionRating.Value) + new string('☆', 5 - SatisfactionRating.Value)
            : "Chưa đánh giá";

        public string SatisfactionTargetDisplay => SatisfactionTarget switch
        {
            "AI" => "Trợ lý AI",
            "Both" => "IT & AI",
            "IT" => "IT Support",
            _ => "IT Support"
        };

        private DateTime _createdAt = DateTime.UtcNow;

        // Lưu chuẩn UTC xuống DB, nhưng khi lấy ra giao diện hiển thị sẽ chuyển sang Giờ Việt Nam (+7)
        public DateTime CreatedAt
        {
            get => _createdAt.Kind == DateTimeKind.Utc ? _createdAt.ToLocalTime() : _createdAt;
            set => _createdAt = value;
        }
    }

    // Bảng lưu lại nhật ký lệnh IT đã bấm điều khiển xuống máy Client (Audit Log)
    public class ActionLogDto
    {
        public int Id { get; set; }                             // Mã nhật ký tự tăng (Primary Key)
        public string TargetMachine { get; set; } = string.Empty;// Tên máy nhận lệnh
        public string CommandName { get; set; } = string.Empty;  // Tên kịch bản (FixPrint, FlushDns)
        public string ExecutedBy { get; set; } = "IT Admin";     // Người thực thi lệnh
        public Guid? ExecutedByUserId { get; set; }              // ID tài khoản thực thi (nếu đăng nhập JWT)
        public DateTime _executedAt  = DateTime.UtcNow; 
        
        // Lưu chuẩn UTC xuống DB, nhưng khi lấy ra giao diện hiển thị sẽ chuyển sang Giờ Việt Nam (+7)
        public DateTime ExecutedAt
        {
            get => _executedAt.Kind == DateTimeKind.Utc ? _executedAt.ToLocalTime() : _executedAt;
            set => _executedAt = value;
        }

    }
}