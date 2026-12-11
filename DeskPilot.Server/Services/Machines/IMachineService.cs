using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services
{
    public interface IMachineService
    {
        // Lấy toàn bộ danh sách máy trạm từ DB
        Task<List<MachineStatusDto>> GetAllAsync(CancellationToken ct = default);

        // Lưu theo lô các snapshot trạng thái máy (insert nếu chưa có, update nếu đã có)
        Task SaveSnapshotsAsync(IReadOnlyCollection<MachineStatusDto> snapshots, CancellationToken ct = default);

        // Đánh dấu toàn bộ máy offline (dùng khi Server khởi động lại)
        Task MarkAllOfflineAsync(CancellationToken ct = default);

        // Đánh dấu hoặc bỏ đánh dấu máy chủ / máy quan trọng
        Task<bool> SetCriticalAsync(string machineName, bool isCritical, CancellationToken ct = default);

        // Kiểm tra máy có phải máy quan trọng (IsCritical hoặc thiết bị loại Server)
        Task<bool> IsCriticalMachineAsync(string machineName, CancellationToken ct = default);
    }
}
