using System;
using System.Collections.Generic;

namespace DeskPilot.Shared.DTO
{
    /// <summary>
    /// Thông báo gửi xuống DeskPilot.Client khi một Ticket vừa được đóng,
    /// kích hoạt hộp thoại đánh giá hài lòng nhanh 1–5 sao (CSAT).
    /// </summary>
    public class TicketClosedNotificationDto
    {
        public int TicketId { get; set; }
        public string MachineName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string ResolvedByName { get; set; } = "IT Admin";
        public DateTime ResolvedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Tổng hợp chỉ số hài lòng khách hàng (CSAT) cho Admin Dashboard & TicketsView.
    /// </summary>
    public class CsatSummaryDto
    {
        public int PeriodDays { get; set; }
        public int TotalRatedTickets { get; set; }
        public double? AverageRating { get; set; }
        public double? ItAverageRating { get; set; }
        public double? AiAverageRating { get; set; }
        public int ItRatedCount { get; set; }
        public int AiRatedCount { get; set; }
        public int FiveStarCount { get; set; }
        public int FourStarCount { get; set; }
        public int ThreeStarCount { get; set; }
        public int TwoStarCount { get; set; }
        public int OneStarCount { get; set; }
        public List<TicketDto> RecentRatings { get; set; } = new();
    }

    /// <summary>
    /// Yêu cầu chụp màn hình từ xa có xin phép từ IT Admin gửi xuống Client.
    /// </summary>
    public class RemoteScreenshotRequestDto
    {
        public string RequestId { get; set; } = Guid.NewGuid().ToString("N");
        public string TargetMachineName { get; set; } = string.Empty;
        public string RequestedBy { get; set; } = "IT Admin";
        public string? Reason { get; set; }
        public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Kết quả phản hồi chụp màn hình từ xa từ Client gửi lên Server & IT Admin.
    /// </summary>
    public class RemoteScreenshotResponseDto
    {
        public string RequestId { get; set; } = string.Empty;
        public string MachineName { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public bool Approved { get; set; }
        public string? ImageUrl { get; set; }
        public string Message { get; set; } = string.Empty;
        public DateTime RespondedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
