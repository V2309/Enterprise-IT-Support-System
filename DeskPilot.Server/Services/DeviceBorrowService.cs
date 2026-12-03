using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services.Common;
using DeskPilot.Server.Services.Devices;
using DeskPilot.Shared.DTO;
using Microsoft.EntityFrameworkCore;

namespace DeskPilot.Server.Services
{
    public class DeviceBorrowService : IDeviceBorrowService
    {
        private readonly AppDbContext _db;
        private readonly IActionLogService _actionLogService;

        public DeviceBorrowService(AppDbContext db, IActionLogService actionLogService)
        {
            _db = db;
            _actionLogService = actionLogService;
        }

        public async Task<List<DeviceBorrowRecordDto>> GetAllAsync(
            string? status = null,
            string? department = null,
            Guid? deviceId = null,
            bool? overdueOnly = null,
            string? search = null,
            CancellationToken ct = default)
        {
            var query = _db.DeviceBorrowRecords
                           .Include(b => b.Device)
                           .AsNoTracking()
                           .AsQueryable();

            if (!string.IsNullOrWhiteSpace(status))
            {
                if (Enum.TryParse<BorrowStatus>(status, true, out var borrowStatus))
                {
                    query = query.Where(b => b.Status == borrowStatus);
                }
            }

            if (!string.IsNullOrWhiteSpace(department))
            {
                query = query.Where(b => b.BorrowerDepartment.ToLower() == department.ToLower());
            }

            if (deviceId.HasValue)
            {
                query = query.Where(b => b.DeviceId == deviceId.Value);
            }

            if (overdueOnly == true)
            {
                var today = DateTime.UtcNow.Date;
                query = query.Where(b => b.Status == BorrowStatus.Borrowing && b.ExpectedReturnDate.HasValue && b.ExpectedReturnDate.Value.Date < today);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{search.Trim()}%";
                query = query.Where(b => EF.Functions.ILike(b.BorrowerName, pattern)
                                      || EF.Functions.ILike(b.BorrowerDepartment, pattern)
                                      || (b.MachineId != null && EF.Functions.ILike(b.MachineId, pattern))
                                      || (b.Device != null && (EF.Functions.ILike(b.Device.Name, pattern) || EF.Functions.ILike(b.Device.DeviceCode, pattern))));
            }

            var list = await query.OrderByDescending(b => b.CreatedAt).ToListAsync(ct);
            return list.Select(MapToDto).ToList();
        }

        public async Task<DeviceBorrowRecordDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            var record = await _db.DeviceBorrowRecords
                                  .Include(b => b.Device)
                                  .AsNoTracking()
                                  .FirstOrDefaultAsync(b => b.Id == id, ct);

            return record == null ? null : MapToDto(record);
        }

        public async Task<List<DeviceDto>> GetAvailableDevicesForBorrowAsync(string? deviceType = null, string? search = null, CancellationToken ct = default)
        {
            var query = _db.Devices
                           .AsNoTracking()
                           .Where(d => d.Status == DeviceStatus.InStock);

            if (!string.IsNullOrWhiteSpace(deviceType) && deviceType != "Tất cả")
            {
                if (Enum.TryParse<DeviceType>(deviceType, true, out var dt))
                {
                    query = query.Where(d => d.DeviceType == dt);
                }
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{search.Trim()}%";
                query = query.Where(d => EF.Functions.ILike(d.Name, pattern)
                                      || EF.Functions.ILike(d.DeviceCode, pattern)
                                      || (d.Model != null && EF.Functions.ILike(d.Model, pattern))
                                      || (d.Specifications != null && EF.Functions.ILike(d.Specifications, pattern)));
            }

            var devices = await query.OrderBy(d => d.Name).ToListAsync(ct);
            return devices.Select(DeviceMapper.ToDto).ToList();
        }

        public async Task<List<DeviceBorrowRecordDto>> GetMyBorrowsAsync(string user, string? machineId = null, CancellationToken ct = default)
        {
            var query = _db.DeviceBorrowRecords
                           .Include(b => b.Device)
                           .AsNoTracking()
                           .AsQueryable();

            var u = user.Trim().ToLower();
            if (!string.IsNullOrWhiteSpace(machineId))
            {
                var m = machineId.Trim().ToLower();
                query = query.Where(b => b.BorrowerName.ToLower() == u || (b.MachineId != null && b.MachineId.ToLower() == m));
            }
            else
            {
                query = query.Where(b => b.BorrowerName.ToLower() == u);
            }

            var list = await query.OrderByDescending(b => b.CreatedAt).ToListAsync(ct);
            return list.Select(MapToDto).ToList();
        }

        public async Task<DeviceBorrowRecordDto> BorrowAsync(BorrowDeviceRequest request, CancellationToken ct = default)
        {
            var device = await _db.Devices.FirstOrDefaultAsync(d => d.Id == request.DeviceId, ct);
            if (device == null)
            {
                throw new InvalidOperationException($"Thiết bị với ID '{request.DeviceId}' không tồn tại.");
            }

            if (device.Status != DeviceStatus.InStock)
            {
                throw new InvalidOperationException($"Thiết bị '{device.DeviceCode}' hiện không sẵn sàng để mượn (trạng thái: {device.Status}).");
            }

            // Cập nhật trạng thái thiết bị sang Borrowed và gán người mượn
            device.Status = DeviceStatus.Borrowed;
            device.Department = request.BorrowerDepartment;
            device.AssignedTo = request.BorrowerName;
            device.UpdatedAt = DateTime.UtcNow;

            var record = new DeviceBorrowRecord
            {
                Id = Guid.NewGuid(),
                DeviceId = request.DeviceId,
                BorrowerName = request.BorrowerName.Trim(),
                BorrowerDepartment = request.BorrowerDepartment.Trim(),
                BorrowerPhone = request.BorrowerPhone?.Trim(),
                BorrowerEmail = request.BorrowerEmail?.Trim(),
                MachineId = request.MachineId?.Trim(),
                BorrowDate = request.BorrowDate.EnsureUtc(),
                ExpectedReturnDate = request.ExpectedReturnDate.EnsureUtc(),
                Status = BorrowStatus.Borrowing,
                Purpose = request.Purpose?.Trim(),
                InitialCondition = request.InitialCondition?.Trim(),
                HandledBy = request.HandledBy?.Trim(),
                Notes = request.Notes?.Trim(),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _db.DeviceBorrowRecords.Add(record);
            await _db.SaveChangesAsync(ct);

            // Ghi log kiểm toán
            await _actionLogService.CreateAsync(
                targetMachine: request.MachineId ?? "N/A",
                commandName: $"Mượn thiết bị [{device.DeviceCode}] {device.Name} -> {record.BorrowerName} ({record.BorrowerDepartment})",
                executedBy: request.HandledBy ?? "Self-Service",
                ct: ct);

            record.Device = device;
            return MapToDto(record);
        }

        public async Task<DeviceBorrowRecordDto?> ReturnAsync(Guid id, ReturnDeviceRequest request, CancellationToken ct = default)
        {
            var record = await _db.DeviceBorrowRecords
                                  .Include(b => b.Device)
                                  .FirstOrDefaultAsync(b => b.Id == id, ct);

            if (record == null) return null;

            if (record.Status != BorrowStatus.Borrowing)
            {
                throw new InvalidOperationException($"Phiếu mượn '{id}' đã được xử lý trước đó (trạng thái: {record.Status}).");
            }

            record.ActualReturnDate = request.ActualReturnDate.EnsureUtc();
            record.ReturnCondition = request.ReturnCondition?.Trim();
            record.ReceivedBy = request.ReceivedBy?.Trim();
            record.Status = BorrowStatus.Returned;
            record.UpdatedAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(request.Notes))
            {
                record.Notes = string.IsNullOrWhiteSpace(record.Notes) 
                    ? request.Notes 
                    : $"{record.Notes}\n[Trả]: {request.Notes}";
            }

            // Cập nhật lại thiết bị
            if (record.Device != null)
            {
                if (Enum.TryParse<DeviceStatus>(request.DeviceNextStatus, true, out var nextStatus))
                {
                    record.Device.Status = nextStatus;
                }
                else
                {
                    record.Device.Status = DeviceStatus.InStock;
                }

                record.Device.AssignedTo = "Kho IT";
                record.Device.UpdatedAt = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync(ct);

            // Ghi log kiểm toán
            await _actionLogService.CreateAsync(
                targetMachine: record.MachineId ?? "N/A",
                commandName: $"Nhận trả thiết bị [{record.Device?.DeviceCode}] {record.Device?.Name} từ {record.BorrowerName} - Tình trạng: {request.ReturnCondition ?? "Bình thường"}",
                executedBy: request.ReceivedBy ?? "IT Staff",
                ct: ct);

            return MapToDto(record);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
        {
            var record = await _db.DeviceBorrowRecords
                                  .Include(b => b.Device)
                                  .FirstOrDefaultAsync(b => b.Id == id, ct);
            if (record == null) return false;

            if (record.Status == BorrowStatus.Borrowing && record.Device != null)
            {
                record.Device.Status = DeviceStatus.InStock;
                record.Device.AssignedTo = "Kho IT";
                record.Device.UpdatedAt = DateTime.UtcNow;
            }

            _db.DeviceBorrowRecords.Remove(record);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        private static DeviceBorrowRecordDto MapToDto(DeviceBorrowRecord b)
        {
            return new DeviceBorrowRecordDto
            {
                Id = b.Id,
                DeviceId = b.DeviceId,
                DeviceCode = b.Device?.DeviceCode ?? string.Empty,
                DeviceName = b.Device?.Name ?? string.Empty,
                DeviceType = b.Device?.DeviceType.ToString() ?? string.Empty,
                SerialNumber = b.Device?.SerialNumber,
                Model = b.Device?.Model,
                BorrowerName = b.BorrowerName,
                BorrowerDepartment = b.BorrowerDepartment,
                BorrowerPhone = b.BorrowerPhone,
                BorrowerEmail = b.BorrowerEmail,
                MachineId = b.MachineId,
                BorrowDate = b.BorrowDate,
                ExpectedReturnDate = b.ExpectedReturnDate,
                ActualReturnDate = b.ActualReturnDate,
                Status = b.Status.ToString(),
                Purpose = b.Purpose,
                InitialCondition = b.InitialCondition,
                ReturnCondition = b.ReturnCondition,
                HandledBy = b.HandledBy,
                ReceivedBy = b.ReceivedBy,
                Notes = b.Notes,
                CreatedAt = b.CreatedAt,
                UpdatedAt = b.UpdatedAt
            };
        }
    }
}
