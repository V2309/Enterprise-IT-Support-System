using DeskPilot.Server.Models.Enums;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services
{
    public interface ITicketService
    {
        // Tạo ticket mới (tự động phân loại Hybrid, tính SLA và tự phân công kỹ thuật viên theo chuyên môn & tải)
        Task<TicketDto> CreateAsync(string machineName, string userName, string description, CancellationToken ct = default);

        // Tạo ticket với tùy chọn ghi đè Priority/Category (dùng cho Alert Rules, Reminder hệ thống...)
        Task<TicketDto> CreateAsync(
            string machineName,
            string userName,
            string description,
            TicketPriority? priorityOverride,
            TicketCategory? categoryOverride,
            string? triageSourceOverride = null,
            bool autoAssign = true,
            CancellationToken ct = default);

        // Lấy các ticket chưa Resolved (sắp xếp theo mức độ khẩn cấp / SLA / mới nhất)
        Task<List<TicketDto>> GetActiveAsync(CancellationToken ct = default);

        // Lấy thông tin 1 ticket theo Id
        Task<TicketDto?> GetByIdAsync(int ticketId, CancellationToken ct = default);

        // Cập nhật thủ công Priority / Category và tính lại hạn SLA
        Task<TicketDto?> UpdateTriageAsync(int ticketId, UpdateTicketTriageRequest request, CancellationToken ct = default);

        // Ghi nhận thời điểm phản hồi đầu tiên (FirstResponseAt) cho các ticket đang mở của một máy
        Task<List<TicketDto>> RecordFirstResponseByMachineAsync(string machineName, CancellationToken ct = default);

        // Đánh dấu hoàn tất ticket + ghi ActionLog. Trả về null nếu không tìm thấy hoặc đã Resolved.
        Task<ActionLogDto?> ResolveAsync(int ticketId, string resolvedBy = "IT Admin", Guid? resolvedByUserId = null, CancellationToken ct = default);

        // Ghi nhận đánh giá hài lòng CSAT (1–5 sao) sau khi Ticket đã đóng
        Task<TicketDto?> RateTicketAsync(int ticketId, string machineName, int rating, string? comment = null, string? target = "IT", CancellationToken ct = default);

        // Tổng hợp chỉ số CSAT theo kỳ (mặc định 30 ngày; 0 = toàn bộ)
        Task<CsatSummaryDto> GetCsatSummaryAsync(int days = 30, CancellationToken ct = default);

        // Gán kỹ thuật viên phụ trách ticket
        Task<TicketDto?> AssignAsync(int ticketId, Guid? assignedToUserId, CancellationToken ct = default);

        // Đánh dấu ticket đã đọc thông báo. Trả về false nếu không tìm thấy.
        Task<bool> MarkAsReadAsync(int ticketId, CancellationToken ct = default);

        // Đánh dấu tất cả ticket chưa đọc thành đã đọc.
        Task<int> MarkAllAsReadAsync(CancellationToken ct = default);
    }
}
