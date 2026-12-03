using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services.Common;
using DeskPilot.Server.Services.Devices;
using DeskPilot.Shared.DTO;
using Microsoft.EntityFrameworkCore;

namespace DeskPilot.Server.Services
{
    public class DeviceService : IDeviceService
    {
        private readonly AppDbContext _db;
        private readonly ILogger<DeviceService> _logger;

        public DeviceService(AppDbContext db, ILogger<DeviceService> logger)
        {
            _db = db;
            _logger = logger;
        }

        public async Task<List<DeviceDto>> GetAllAsync(
            string? department = null,
            string? status = null,
            string? deviceType = null,
            string? search = null,
            CancellationToken ct = default)
        {
            var query = _db.Devices.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(department))
            {
                query = query.Where(d => d.Department != null && d.Department.ToLower() == department.ToLower());
            }

            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<DeviceStatus>(status, true, out var parsedStatus))
            {
                query = query.Where(d => d.Status == parsedStatus);
            }

            if (!string.IsNullOrWhiteSpace(deviceType) && Enum.TryParse<DeviceType>(deviceType, true, out var parsedType))
            {
                query = query.Where(d => d.DeviceType == parsedType);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var pattern = $"%{search.Trim()}%";
                query = query.Where(d =>
                    EF.Functions.ILike(d.DeviceCode, pattern) ||
                    EF.Functions.ILike(d.Name, pattern) ||
                    (d.SerialNumber != null && EF.Functions.ILike(d.SerialNumber, pattern)) ||
                    (d.AssignedTo != null && EF.Functions.ILike(d.AssignedTo, pattern)) ||
                    (d.IpAddress != null && EF.Functions.ILike(d.IpAddress, pattern)));
            }

            var devices = await query
                .OrderByDescending(d => d.UpdatedAt)
                .ToListAsync(ct);

            return devices.Select(DeviceMapper.ToDto).ToList();
        }

        public async Task<DeviceDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
        {
            var device = await _db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
            return device == null ? null : DeviceMapper.ToDto(device);
        }

        public async Task<DeviceDto?> GetByCodeAsync(string deviceCode, CancellationToken ct = default)
        {
            var device = await _db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.DeviceCode.ToLower() == deviceCode.Trim().ToLower(), ct);
            return device == null ? null : DeviceMapper.ToDto(device);
        }

        public async Task<DeviceDto> CreateAsync(DeviceUpsertRequest request, CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            var device = new Device
            {
                DeviceCode = request.DeviceCode.Trim(),
                Name = request.Name.Trim(),
                DeviceType = EnumParser.ParseOrDefault(request.DeviceType, DeviceType.Computer),
                SerialNumber = request.SerialNumber?.Trim(),
                Model = request.Model?.Trim(),
                Manufacturer = request.Manufacturer?.Trim(),
                IpAddress = request.IpAddress?.Trim(),
                MacAddress = request.MacAddress?.Trim(),
                Department = request.Department?.Trim(),
                AssignedTo = request.AssignedTo?.Trim(),
                Status = EnumParser.ParseOrDefault(request.Status, DeviceStatus.InUse),
                Specifications = request.Specifications?.Trim(),
                Notes = request.Notes?.Trim(),
                PurchaseDate = request.PurchaseDate,
                WarrantyExpiry = request.WarrantyExpiry,
                CreatedAt = now,
                UpdatedAt = now
            };

            _db.Devices.Add(device);
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation("[DEVICE] Đã tạo thiết bị mới: {DeviceCode} - {Name}", device.DeviceCode, device.Name);

            return DeviceMapper.ToDto(device);
        }

        public async Task<BulkImportResultDto> ImportAsync(List<DeviceUpsertRequest> requests, CancellationToken ct = default)
        {
            var result = new BulkImportResultDto { TotalCount = requests.Count };
            if (requests.Count == 0) return result;

            var existingCodes = new HashSet<string>(
                await _db.Devices.AsNoTracking().Select(d => d.DeviceCode.ToLower()).ToListAsync(ct),
                StringComparer.OrdinalIgnoreCase);

            var now = DateTime.UtcNow;
            var toAdd = new List<Device>();

            for (int i = 0; i < requests.Count; i++)
            {
                var req = requests[i];
                int rowNum = i + 1;
                var code = req.DeviceCode?.Trim() ?? string.Empty;
                var name = req.Name?.Trim() ?? string.Empty;

                if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(name))
                {
                    result.FailedCount++;
                    result.Errors.Add($"Dòng {rowNum}: Thiếu Mã thiết bị (DeviceCode) hoặc Tên thiết bị (Name).");
                    continue;
                }

                if (!existingCodes.Add(code))
                {
                    result.SkippedCount++;
                    result.Errors.Add($"Dòng {rowNum} ({code}): Mã thiết bị đã tồn tại hoặc bị trùng trong file.");
                    continue;
                }

                toAdd.Add(new Device
                {
                    DeviceCode = code,
                    Name = name,
                    DeviceType = EnumParser.ParseOrDefault(req.DeviceType, DeviceType.Computer),
                    SerialNumber = req.SerialNumber?.Trim(),
                    Model = req.Model?.Trim(),
                    Manufacturer = req.Manufacturer?.Trim(),
                    IpAddress = req.IpAddress?.Trim(),
                    MacAddress = req.MacAddress?.Trim(),
                    Department = req.Department?.Trim(),
                    AssignedTo = req.AssignedTo?.Trim(),
                    Status = EnumParser.ParseOrDefault(req.Status, DeviceStatus.InUse),
                    Specifications = req.Specifications?.Trim(),
                    Notes = req.Notes?.Trim(),
                    PurchaseDate = req.PurchaseDate?.ToUniversalTime(),
                    WarrantyExpiry = req.WarrantyExpiry?.ToUniversalTime(),
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }

            if (toAdd.Count > 0)
            {
                _db.Devices.AddRange(toAdd);
                await _db.SaveChangesAsync(ct);
                result.ImportedCount = toAdd.Count;
                _logger.LogInformation("[DEVICE IMPORT] Đã import {Count} thiết bị.", toAdd.Count);
            }

            return result;
        }

        public async Task<DeviceDto?> UpdateAsync(Guid id, DeviceUpsertRequest request, CancellationToken ct = default)
        {
            var device = await _db.Devices.FindAsync(new object[] { id }, ct);
            if (device == null) return null;

            device.DeviceCode = request.DeviceCode.Trim();
            device.Name = request.Name.Trim();
            device.DeviceType = EnumParser.ParseOrDefault(request.DeviceType, DeviceType.Computer);
            device.SerialNumber = request.SerialNumber?.Trim();
            device.Model = request.Model?.Trim();
            device.Manufacturer = request.Manufacturer?.Trim();
            device.IpAddress = request.IpAddress?.Trim();
            device.MacAddress = request.MacAddress?.Trim();
            device.Department = request.Department?.Trim();
            device.AssignedTo = request.AssignedTo?.Trim();
            device.Status = EnumParser.ParseOrDefault(request.Status, DeviceStatus.InUse);
            device.Specifications = request.Specifications?.Trim();
            device.Notes = request.Notes?.Trim();
            device.PurchaseDate = request.PurchaseDate;
            device.WarrantyExpiry = request.WarrantyExpiry;
            device.UpdatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);

            _logger.LogInformation("[DEVICE] Đã cập nhật thiết bị: {DeviceCode} - {Name}", device.DeviceCode, device.Name);

            return DeviceMapper.ToDto(device);
        }

        public async Task<bool> DeleteAsync(Guid id, CancellationToken ct = default)
        {
            var device = await _db.Devices.FindAsync(new object[] { id }, ct);
            if (device == null) return false;

            _db.Devices.Remove(device);
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation("[DEVICE] Đã xóa thiết bị #{Id} - {DeviceCode}", id, device.DeviceCode);
            return true;
        }
    }
}
