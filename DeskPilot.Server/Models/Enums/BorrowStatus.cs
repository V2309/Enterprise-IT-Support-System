namespace DeskPilot.Server.Models.Enums
{
    public enum BorrowStatus
    {
        Pending,    // Chờ IT duyệt
        Borrowing,  // Đang mượn
        Returned,   // Đã hoàn trả
        Rejected,   // Đã từ chối
        Overdue     // Quá hạn
    }
}
