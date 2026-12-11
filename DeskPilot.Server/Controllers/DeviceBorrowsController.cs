using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Security;
using DeskPilot.Server.Services;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.Mvc;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/device-borrows")]
    [Route("api/deviceborrows")]
    public class DeviceBorrowsController : ControllerBase
    {
        private readonly IDeviceBorrowService _borrowService;

        public DeviceBorrowsController(IDeviceBorrowService borrowService)
        {
            _borrowService = borrowService;
        }

        // GET api/device-borrows?status=Borrowing&department=KeToan&search=Dell
        [HttpGet]
        [RequirePermission(Permissions.AssetsView, Permissions.AssetsManage)]
        public async Task<ActionResult<List<DeviceBorrowRecordDto>>> GetAll(
            [FromQuery] string? status,
            [FromQuery] string? department,
            [FromQuery] Guid? deviceId,
            [FromQuery] bool? overdueOnly,
            [FromQuery] string? search,
            CancellationToken ct = default)
        {
            var list = await _borrowService.GetAllAsync(status, department, deviceId, overdueOnly, search, ct);
            return Ok(list);
        }

        // GET api/device-borrows/available-devices
        [HttpGet("available-devices")]
        [AllowPublicPortal]
        public async Task<ActionResult<List<DeviceDto>>> GetAvailableDevices(
            [FromQuery] string? deviceType,
            [FromQuery] string? search,
            CancellationToken ct = default)
        {
            var devices = await _borrowService.GetAvailableDevicesForBorrowAsync(deviceType, search, ct);
            return Ok(devices);
        }

        // GET api/device-borrows/my?user=NguyenVanA&machineId=PC-01
        [HttpGet("my")]
        [AllowPublicPortal]
        public async Task<ActionResult<List<DeviceBorrowRecordDto>>> GetMyBorrows(
            [FromQuery] string user,
            [FromQuery] string? machineId,
            CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(user))
            {
                return BadRequest(new { message = "Tham số user là bắt buộc." });
            }

            var list = await _borrowService.GetMyBorrowsAsync(user, machineId, ct);
            return Ok(list);
        }

        // GET api/device-borrows/{id:guid}
        [HttpGet("{id:guid}")]
        [RequirePermission(Permissions.AssetsView, Permissions.AssetsManage)]
        public async Task<ActionResult<DeviceBorrowRecordDto>> GetById(Guid id, CancellationToken ct = default)
        {
            var record = await _borrowService.GetByIdAsync(id, ct);
            if (record == null)
            {
                return NotFound(new { message = $"Không tìm thấy phiếu mượn '{id}'." });
            }
            return Ok(record);
        }

        // POST api/device-borrows (Đăng ký mượn)
        [HttpPost]
        [AllowPublicPortal]
        public async Task<ActionResult<DeviceBorrowRecordDto>> Borrow(
            [FromBody] BorrowDeviceRequest request,
            CancellationToken ct = default)
        {
            if (request.DeviceId == Guid.Empty)
            {
                return BadRequest(new { message = "DeviceId là bắt buộc." });
            }
            if (string.IsNullOrWhiteSpace(request.BorrowerName))
            {
                return BadRequest(new { message = "Họ tên người mượn là bắt buộc." });
            }
            if (string.IsNullOrWhiteSpace(request.BorrowerDepartment))
            {
                return BadRequest(new { message = "Phòng ban người mượn là bắt buộc." });
            }

            try
            {
                var created = await _borrowService.BorrowAsync(request, ct);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // POST api/device-borrows/{id:guid}/approve (IT duyệt & bàn giao thiết bị)
        [HttpPost("{id:guid}/approve")]
        [RequirePermission(Permissions.AssetsManage)]
        public async Task<ActionResult<DeviceBorrowRecordDto>> Approve(
            Guid id,
            [FromBody] ApproveBorrowRequest? request,
            CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            try
            {
                var updated = await _borrowService.ApproveAsync(id, request, auth.OperatorName, auth.UserId, ct);
                if (updated == null)
                {
                    return NotFound(new { message = $"Không tìm thấy phiếu mượn '{id}'." });
                }
                return Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // POST api/device-borrows/{id:guid}/reject (IT từ chối yêu cầu mượn)
        [HttpPost("{id:guid}/reject")]
        [RequirePermission(Permissions.AssetsManage)]
        public async Task<ActionResult<DeviceBorrowRecordDto>> Reject(
            Guid id,
            [FromBody] RejectBorrowRequest request,
            CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            try
            {
                var updated = await _borrowService.RejectAsync(id, request ?? new RejectBorrowRequest(), auth.OperatorName, auth.UserId, ct);
                if (updated == null)
                {
                    return NotFound(new { message = $"Không tìm thấy phiếu mượn '{id}'." });
                }
                return Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // POST api/device-borrows/{id:guid}/return (Nhận trả thiết bị)
        [HttpPost("{id:guid}/return")]
        [RequirePermission(Permissions.AssetsManage)]
        public async Task<ActionResult<DeviceBorrowRecordDto>> Return(
            Guid id,
            [FromBody] ReturnDeviceRequest request,
            CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            if (string.IsNullOrWhiteSpace(request.ReceivedBy))
            {
                request.ReceivedBy = auth.OperatorName;
            }

            try
            {
                var updated = await _borrowService.ReturnAsync(id, request, auth.UserId, ct);
                if (updated == null)
                {
                    return NotFound(new { message = $"Không tìm thấy phiếu mượn '{id}'." });
                }
                return Ok(updated);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // DELETE api/device-borrows/{id:guid}
        [HttpDelete("{id:guid}")]
        [RequirePermission(Permissions.AssetsManage)]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct = default)
        {
            var success = await _borrowService.DeleteAsync(id, ct);
            if (!success)
            {
                return NotFound(new { message = $"Không tìm thấy phiếu mượn '{id}'." });
            }
            return NoContent();
        }
    }
}
