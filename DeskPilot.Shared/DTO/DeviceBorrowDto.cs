using System;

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
        public string Status { get; set; } = "Borrowing";

        public string? Purpose { get; set; }
        public string? InitialCondition { get; set; }
        public string? ReturnCondition { get; set; }

        public string? HandledBy { get; set; }
        public string? ReceivedBy { get; set; }
        public string? Notes { get; set; }

        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        // Helpers cho hiển thị giao diện
        public bool IsOverdue => Status == "Borrowing" && ExpectedReturnDate.HasValue && ExpectedReturnDate.Value.Date < DateTime.Today;
        public bool CanReturn => Status != "Returned";
        public bool IsReturned => Status == "Returned";

        public string DisplayStatus => IsOverdue ? "Quá hạn" : Status switch
        {
            "Borrowing" => "Đang mượn",
            "Returned" => "Đã trả",
            "Overdue" => "Quá hạn",
            _ => Status
        };

        public string StatusBgColor => IsOverdue ? "#fef2f2" : Status switch
        {
            "Borrowing" => "#eff6ff",
            "Returned" => "#ecfdf5",
            _ => "#f1f5f9"
        };

        public string StatusFgColor => IsOverdue ? "#dc2626" : Status switch
        {
            "Borrowing" => "#2563eb",
            "Returned" => "#059669",
            _ => "#64748b"
        };

        public string StatusBorderColor => IsOverdue ? "#fecaca" : Status switch
        {
            "Borrowing" => "#bfdbfe",
            "Returned" => "#a7f3d0",
            _ => "#e2e8f0"
        };

        public string StatusDotColor => IsOverdue ? "#ef4444" : Status switch
        {
            "Borrowing" => "#3b82f6",
            "Returned" => "#10b981",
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

    public class ReturnDeviceRequest
    {
        public DateTime ActualReturnDate { get; set; } = DateTime.UtcNow;
        public string? ReturnCondition { get; set; }
        public string? ReceivedBy { get; set; }
        public string DeviceNextStatus { get; set; } = "InStock"; // InStock, Maintenance, Broken
        public string? Notes { get; set; }
    }
}
