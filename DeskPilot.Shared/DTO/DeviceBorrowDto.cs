using System;
using System.Collections.Generic;

namespace DeskPilot.Shared.DTO
{
    public class DeviceBorrowRecordDto
    {
        public Guid Id { get; set; }
        public Guid DeviceId { get; set; }

        // Thông tin thiết bị
        public string DeviceCode { get; set; } = string.Empty;
        public string DeviceName { get; set; } = string.Empty;
        public string DeviceType { get; set; } = string.Empty;
        public string? SerialNumber { get; set; }
        public string? Model { get; set; }

        // Thông tin người mượn
        public string BorrowerName { get; set; } = string.Empty;
        public string BorrowerDepartment { get; set; } = string.Empty;
        public string? BorrowerPhone { get; set; }
        public string? BorrowerEmail { get; set; }
        public string? MachineId { get; set; }

        // Thời gian & Trạng thái
        public DateTime BorrowDate { get; set; }
        public DateTime? ExpectedReturnDate { get; set; }
        public DateTime? ActualReturnDate { get; set; }
        public string Status { get; set; } = "Pending";

        public string? Purpose { get; set; }
        public string? InitialCondition { get; set; }
        public string? ReturnCondition { get; set; }

        public string? HandledBy { get; set; }
        public string? ReceivedBy { get; set; }
        public Guid? ApprovedByUserId { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? RejectionReason { get; set; }
        public string? Notes { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        // Helpers cho hiển thị giao diện
        public bool IsPending => Status == "Pending";
        public bool IsRejected => Status == "Rejected";
        public bool IsOverdue => Status == "Borrowing" && ExpectedReturnDate.HasValue && ExpectedReturnDate.Value.Date < DateTime.Today;
        public bool CanApproveOrReject => Status == "Pending";
        public bool CanReturn => Status == "Borrowing" || Status == "Overdue";
        public bool IsReturned => Status == "Returned";

        public string DisplayStatus => IsOverdue ? "Quá hạn" : Status switch
        {
            "Pending" => "Chờ duyệt",
            "Borrowing" => "Đang mượn",
            "Returned" => "Đã trả",
            "Rejected" => "Đã từ chối",
            "Overdue" => "Quá hạn",
            _ => Status
        };

        public string StatusBgColor => IsOverdue ? "#fef2f2" : Status switch
        {
            "Pending" => "#fffbeb",
            "Borrowing" => "#eff6ff",
            "Returned" => "#ecfdf5",
            "Rejected" => "#fef2f2",
            _ => "#f1f5f9"
        };

        public string StatusFgColor => IsOverdue ? "#dc2626" : Status switch
        {
            "Pending" => "#b45309",
            "Borrowing" => "#2563eb",
            "Returned" => "#059669",
            "Rejected" => "#dc2626",
            _ => "#64748b"
        };

        public string StatusBorderColor => IsOverdue ? "#fecaca" : Status switch
        {
            "Pending" => "#fde68a",
            "Borrowing" => "#bfdbfe",
            "Returned" => "#a7f3d0",
            "Rejected" => "#fecaca",
            _ => "#e2e8f0"
        };

        public string StatusDotColor => IsOverdue ? "#ef4444" : Status switch
        {
            "Pending" => "#f59e0b",
            "Borrowing" => "#3b82f6",
            "Returned" => "#10b981",
            "Rejected" => "#ef4444",
            _ => "#94a3b8"
        };
    }

    public class BorrowDeviceRequest
    {
        public Guid DeviceId { get; set; }
        public string BorrowerName { get; set; } = string.Empty;
        public string BorrowerDepartment { get; set; } = string.Empty;
        public string? BorrowerPhone { get; set; }
        public string? BorrowerEmail { get; set; }
        public string? MachineId { get; set; }
        public DateTime BorrowDate { get; set; } = DateTime.UtcNow;
        public DateTime? ExpectedReturnDate { get; set; }
        public string? Purpose { get; set; }
        public string? InitialCondition { get; set; }
        public string? HandledBy { get; set; }
        public string? Notes { get; set; }
    }

    public class ApproveBorrowRequest
    {
        public string? InitialCondition { get; set; }
        public string? Notes { get; set; }
    }

    public class RejectBorrowRequest
    {
        public string Reason { get; set; } = string.Empty;
    }

    public class ReturnDeviceRequest
    {
        public DateTime ActualReturnDate { get; set; } = DateTime.UtcNow;
        public string? ReturnCondition { get; set; }
        public string? ReceivedBy { get; set; }
        public string DeviceNextStatus { get; set; } = "InStock"; // InStock, Maintenance, Broken
        public string? Notes { get; set; }
    }

    public class PublicDeviceDetailDto
    {
        public DeviceDto Device { get; set; } = new();
        public bool HasPendingBorrow { get; set; }
        public List<DeviceBorrowRecordDto> RecentBorrows { get; set; } = new();
        public List<MaintenanceScheduleDto> RecentMaintenances { get; set; } = new();
    }

    public class PublicReportIssueRequest
    {
        public string ReporterName { get; set; } = string.Empty;
        public string? Department { get; set; }
        public string Description { get; set; } = string.Empty;
    }
}
