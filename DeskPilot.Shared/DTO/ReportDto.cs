using System;

namespace DeskPilot.Shared.DTO
{
    public class ReportSummaryDto
    {
        public int PeriodDays { get; set; }
        public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
        public string GeneratedBy { get; set; } = "IT Admin";

        // Tickets & MTTR & CSAT
        public int TotalTickets { get; set; }
        public int OpenTickets { get; set; }
        public int ResolvedTickets { get; set; }
        public double? AvgResolutionMinutes { get; set; }
        public int RatedTicketsCount { get; set; }
        public double? AverageCsatRating { get; set; }

        // Devices
        public int TotalDevices { get; set; }
        public int InUseDevices { get; set; }
        public int InStockDevices { get; set; }
        public int BorrowedDevices { get; set; }
        public int MaintenanceDevices { get; set; }
        public int BrokenDevices { get; set; }

        // Borrows
        public int TotalBorrows { get; set; }
        public int PendingBorrows { get; set; }
        public int ActiveBorrows { get; set; }
        public int OverdueBorrows { get; set; }
        public int ReturnedBorrows { get; set; }

        // Maintenance & Audit Logs
        public int TotalMaintenance { get; set; }
        public int OverdueMaintenance { get; set; }
        public int TotalActionLogs { get; set; }
    }

    public class ReminderRunResultDto
    {
        public int MaintenanceTicketsCreated { get; set; }
        public int WarrantyTicketsCreated { get; set; }
        public int BorrowDueSoonTicketsCreated { get; set; }
        public int BorrowOverdueTicketsCreated { get; set; }
        public int BorrowerEmailsSent { get; set; }
        public int SkippedDuplicates { get; set; }
        public DateTime ExecutedAtUtc { get; set; } = DateTime.UtcNow;
        public string Summary =>
            $"Đã tạo {MaintenanceTicketsCreated} phiếu bảo trì, {WarrantyTicketsCreated} cảnh báo bảo hành, " +
            $"{BorrowDueSoonTicketsCreated} nhắc sắp đến hạn trả & {BorrowOverdueTicketsCreated} phiếu mượn quá hạn " +
            $"(gửi {BorrowerEmailsSent} email người mượn, bỏ qua {SkippedDuplicates} mục đã có phiếu mở).";
    }
}
