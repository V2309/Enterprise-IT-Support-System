using System;
using DeskPilot.Server.Models.Enums;

namespace DeskPilot.Server.Models
{
    public class DeviceBorrowRecord
    {
        public Guid Id { get; set; }

        public Guid DeviceId { get; set; }
        public virtual Device? Device { get; set; }

        public string BorrowerName { get; set; } = string.Empty;       // Tên người mượn
        public string BorrowerDepartment { get; set; } = string.Empty; // Phòng ban người mượn
        public string? BorrowerPhone { get; set; }                     // SĐT liên hệ
        public string? BorrowerEmail { get; set; }                     // Email
        public string? MachineId { get; set; }                         // Mã máy trạm gửi yêu cầu mượn

        public DateTime BorrowDate { get; set; } = DateTime.UtcNow;    // Ngày bắt đầu mượn
        public DateTime? ExpectedReturnDate { get; set; }              // Ngày dự kiến trả
        public DateTime? ActualReturnDate { get; set; }                // Ngày thực tế trả

        public BorrowStatus Status { get; set; } = BorrowStatus.Pending;

        public string? Purpose { get; set; }                           // Mục đích mượn
        public string? InitialCondition { get; set; }                  // Tình trạng khi bàn giao
        public string? ReturnCondition { get; set; }                   // Tình trạng khi nhận lại

        public string? HandledBy { get; set; }                         // IT phụ trách bàn giao
        public string? ReceivedBy { get; set; }                        // IT phụ trách nhận trả
        public Guid? ApprovedByUserId { get; set; }                    // ID người duyệt / từ chối
        public string? ApprovedBy { get; set; }                        // Tên người duyệt / từ chối
        public DateTime? ApprovedAt { get; set; }                      // Thời điểm duyệt / từ chối
        public string? RejectionReason { get; set; }                   // Lý do từ chối (nếu Rejected)
        public string? Notes { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}
