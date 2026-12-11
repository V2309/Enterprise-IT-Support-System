using DeskPilot.Server.Hubs;
using DeskPilot.Server.Security;
using DeskPilot.Server.Services;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DevicesController : ControllerBase
    {
        private readonly IDeviceService _deviceService;
        private readonly IDeviceBorrowService _borrowService;
        private readonly IMaintenanceService _maintenanceService;
        private readonly ITicketService _ticketService;
        private readonly IHubContext<SupportHub> _hubContext;

        public DevicesController(
            IDeviceService deviceService,
            IDeviceBorrowService borrowService,
            IMaintenanceService maintenanceService,
            ITicketService ticketService,
            IHubContext<SupportHub> hubContext)
        {
            _deviceService = deviceService;
            _borrowService = borrowService;
            _maintenanceService = maintenanceService;
            _ticketService = ticketService;
            _hubContext = hubContext;
        }

        // GET api/devices/public/{code} — Trang quét mã QR thiết bị (không cần đăng nhập)
        [HttpGet("public/{code}")]
        [AllowPublicPortal]
        public async Task<ActionResult<PublicDeviceDetailDto>> GetPublicByCode(string code, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(code))
                return BadRequest(new { message = "Mã thiết bị không hợp lệ." });

            var device = await _deviceService.GetByCodeAsync(code.Trim(), ct);
            if (device == null)
                return NotFound(new { message = $"Không tìm thấy thiết bị với mã '{code}'." });

            var borrows = await _borrowService.GetAllAsync(deviceId: device.Id, ct: ct);
            var maintenances = await _maintenanceService.GetAllAsync(deviceId: device.Id, ct: ct);

            return Ok(new PublicDeviceDetailDto
            {
                Device = device,
                HasPendingBorrow = borrows.Any(b => b.Status == "Pending"),
                RecentBorrows = borrows.Take(5).ToList(),
                RecentMaintenances = maintenances.Take(5).ToList()
            });
        }

        // POST api/devices/public/{code}/report-issue — Báo hỏng nhanh sau khi quét mã QR
        [HttpPost("public/{code}/report-issue")]
        [AllowPublicPortal]
        public async Task<ActionResult<TicketDto>> ReportIssueByQr(
            string code,
            [FromBody] PublicReportIssueRequest request,
            CancellationToken ct = default)
        {
            var device = await _deviceService.GetByCodeAsync(code?.Trim() ?? "", ct);
            if (device == null)
                return NotFound(new { message = $"Không tìm thấy thiết bị với mã '{code}'." });

            var reporter = string.IsNullOrWhiteSpace(request?.ReporterName) ? "Nhân viên (QR)" : request.ReporterName.Trim();
            var desc = (request?.Description ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(desc))
                return BadRequest(new { message = "Vui lòng mô tả tình trạng lỗi của thiết bị." });

            var deptSuffix = string.IsNullOrWhiteSpace(request?.Department) ? "" : $" - {request.Department.Trim()}";
            var fullDesc = $"[QR Báo hỏng • {device.DeviceCode} - {device.Name}{deptSuffix}] {desc}";

            var ticket = await _ticketService.CreateAsync(device.DeviceCode, reporter, fullDesc, ct);
            await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                .SendAsync("ReceiveNewTicket", ticket, cancellationToken: ct);

            return Ok(ticket);
        }

        // GET api/devices?department=KeToan&status=InUse&deviceType=Computer&search=Dell
        [HttpGet]
        [RequirePermission(Permissions.AssetsView, Permissions.AssetsManage)]
        public async Task<ActionResult<List<DeviceDto>>> GetAll(
            [FromQuery] string? department,
            [FromQuery] string? status,
            [FromQuery] string? deviceType,
            [FromQuery] string? search,
            CancellationToken ct = default)
        {
            var devices = await _deviceService.GetAllAsync(department, status, deviceType, search, ct);
            return Ok(devices);
        }

        // GET api/devices/{id:guid}
        [HttpGet("{id:guid}")]
        [RequirePermission(Permissions.AssetsView, Permissions.AssetsManage)]
        public async Task<ActionResult<DeviceDto>> GetById(Guid id, CancellationToken ct = default)
        {
            var device = await _deviceService.GetByIdAsync(id, ct);
            if (device == null)
            {
                return NotFound(new { message = $"Thiết bị với ID '{id}' không tồn tại." });
            }
            return Ok(device);
        }

        // POST api/devices
        [HttpPost]
        [RequirePermission(Permissions.AssetsManage)]
        public async Task<ActionResult<DeviceDto>> Create([FromBody] DeviceUpsertRequest request, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(request.DeviceCode) || string.IsNullOrWhiteSpace(request.Name))
            {
                return BadRequest(new { message = "Mã thiết bị (DeviceCode) và Tên thiết bị (Name) là bắt buộc." });
            }

            var existing = await _deviceService.GetByCodeAsync(request.DeviceCode, ct);
            if (existing != null)
            {
                return Conflict(new { message = $"Mã thiết bị '{request.DeviceCode}' đã tồn tại trong hệ thống." });
            }

            var created = await _deviceService.CreateAsync(request, ct);
            return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
        }

        // POST api/devices/import
        [HttpPost("import")]
        [RequirePermission(Permissions.AssetsManage)]
        public async Task<ActionResult<BulkImportResultDto>> Import([FromBody] List<DeviceUpsertRequest> requests, CancellationToken ct = default)
        {
            if (requests == null || requests.Count == 0)
            {
                return BadRequest(new { message = "Danh sách thiết bị import không được để trống." });
            }

            var result = await _deviceService.ImportAsync(requests, ct);
            return Ok(result);
        }

        // PUT api/devices/{id:guid}
        [HttpPut("{id:guid}")]
        [RequirePermission(Permissions.AssetsManage)]
        public async Task<ActionResult<DeviceDto>> Update(Guid id, [FromBody] DeviceUpsertRequest request, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(request.DeviceCode) || string.IsNullOrWhiteSpace(request.Name))
            {
                return BadRequest(new { message = "Mã thiết bị (DeviceCode) và Tên thiết bị (Name) là bắt buộc." });
            }

            var existingWithCode = await _deviceService.GetByCodeAsync(request.DeviceCode, ct);
            if (existingWithCode != null && existingWithCode.Id != id)
            {
                return Conflict(new { message = $"Mã thiết bị '{request.DeviceCode}' đã được sử dụng bởi thiết bị khác." });
            }

            var updated = await _deviceService.UpdateAsync(id, request, ct);
            if (updated == null)
            {
                return NotFound(new { message = $"Thiết bị với ID '{id}' không tồn tại." });
            }

            return Ok(updated);
        }

        // DELETE api/devices/{id:guid}
        [HttpDelete("{id:guid}")]
        [RequirePermission(Permissions.AssetsManage)]
        public async Task<ActionResult> Delete(Guid id, CancellationToken ct = default)
        {
            var success = await _deviceService.DeleteAsync(id, ct);
            if (!success)
            {
                return NotFound(new { message = $"Thiết bị với ID '{id}' không tồn tại." });
            }

            return NoContent();
        }
    }
}
