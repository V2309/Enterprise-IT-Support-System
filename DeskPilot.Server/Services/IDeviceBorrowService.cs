using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services
{
    public interface IDeviceBorrowService
    {
        Task<List<DeviceBorrowRecordDto>> GetAllAsync(
            string? status = null,
            string? department = null,
            Guid? deviceId = null,
            bool? overdueOnly = null,
            string? search = null,
            CancellationToken ct = default);

        Task<DeviceBorrowRecordDto?> GetByIdAsync(Guid id, CancellationToken ct = default);

        Task<List<DeviceDto>> GetAvailableDevicesForBorrowAsync(string? deviceType = null, string? search = null, CancellationToken ct = default);

        Task<List<DeviceBorrowRecordDto>> GetMyBorrowsAsync(string user, string? machineId = null, CancellationToken ct = default);

        Task<DeviceBorrowRecordDto> BorrowAsync(BorrowDeviceRequest request, CancellationToken ct = default);

        Task<DeviceBorrowRecordDto?> ReturnAsync(Guid id, ReturnDeviceRequest request, CancellationToken ct = default);

        Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);
    }
}
