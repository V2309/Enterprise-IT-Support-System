using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using DeskPilot.Server.Hubs;
using DeskPilot.Server.Security;
using DeskPilot.Server.Services;
using DeskPilot.Server.Services.Storage;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class MachinesController : ControllerBase
    {
        private readonly MachineStateCache _machineCache;
        private readonly IMachineService _machineService;
        private readonly IImageStorageService _imageStorage;
        private readonly IHubContext<SupportHub> _hubContext;

        private static readonly string[] AllowedExtensions = { ".png", ".jpg", ".jpeg", ".webp" };
        private const long MaxFileSize = 15 * 1024 * 1024; // 15 MB

        public MachinesController(
            MachineStateCache machineCache,
            IMachineService machineService,
            IImageStorageService imageStorage,
            IHubContext<SupportHub> hubContext)
        {
            _machineCache = machineCache;
            _machineService = machineService;
            _imageStorage = imageStorage;
            _hubContext = hubContext;
        }

        // GET api/machines  (đọc từ cache RAM - luôn là trạng thái mới nhất)
        [HttpGet]
        public ActionResult<List<MachineStatusDto>> GetAll()
        {
            return Ok(_machineCache.GetAll());
        }

        // PUT api/machines/{machineName}/critical  (Đánh dấu máy chủ / máy quan trọng)
        [HttpPut("{machineName}/critical")]
        [RequirePermission(Permissions.AlertsManage, Permissions.DashboardView)]
        public async Task<IActionResult> SetCritical(string machineName, [FromBody] SetMachineCriticalRequest request, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(machineName))
                return BadRequest(new { message = "Thiếu tên máy trạm." });

            var isCritical = request?.IsCritical ?? false;
            await _machineService.SetCriticalAsync(machineName, isCritical, ct);
            var updated = _machineCache.SetCritical(machineName, isCritical);
            if (updated != null)
            {
                await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                    .SendAsync("ReceiveMachineStatus", updated, ct);
            }

            return Ok(new { machineName, isCritical });
        }

        // POST api/machines/screenshot-upload  (Agent tải ảnh chụp màn hình có xin phép lên ImageKit /screenshots)
        [HttpPost("screenshot-upload")]
        [AllowAgentApi]
        public async Task<IActionResult> UploadRemoteScreenshot([FromForm] IFormFile? file)
        {
            if (file == null || file.Length == 0)
            {
                return BadRequest(new { message = "Không tìm thấy ảnh chụp màn hình tải lên." });
            }

            if (file.Length > MaxFileSize)
            {
                return BadRequest(new { message = "Ảnh chụp màn hình vượt quá giới hạn 15MB." });
            }

            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (string.IsNullOrEmpty(extension)) extension = ".png";
            if (!AllowedExtensions.Contains(extension))
            {
                return BadRequest(new { message = "Định dạng ảnh không hỗ trợ. Chỉ chấp nhận png, jpg, jpeg, webp." });
            }

            try
            {
                await using var stream = file.OpenReadStream();
                var safeFileName = $"screen_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}{extension}";
                var url = await _imageStorage.UploadImageAsync(stream, safeFileName, "/screenshots");
                return Ok(new { url });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { message = "Lỗi khi lưu ảnh chụp màn hình: " + ex.Message });
            }
        }
    }
}
