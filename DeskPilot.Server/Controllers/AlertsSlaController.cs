using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Security;
using DeskPilot.Server.Services;
using DeskPilot.Server.Services.AlertsSla;
using DeskPilot.Server.Services.Background;
using DeskPilot.Server.Services.Notifications;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.Mvc;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/alerts-sla")]
    public class AlertsSlaController : ControllerBase
    {
        private readonly ISlaAlertService _slaAlertService;
        private readonly INotificationDispatcher _notificationDispatcher;
        private readonly IMaintenanceReminderRunner _reminderRunner;
        private readonly SlaMonitorService _slaMonitorService;

        public AlertsSlaController(
            ISlaAlertService slaAlertService,
            INotificationDispatcher notificationDispatcher,
            IMaintenanceReminderRunner reminderRunner,
            SlaMonitorService slaMonitorService)
        {
            _slaAlertService = slaAlertService;
            _notificationDispatcher = notificationDispatcher;
            _reminderRunner = reminderRunner;
            _slaMonitorService = slaMonitorService;
        }

        // ==================== SLA POLICIES ====================

        [HttpGet("sla-policies")]
        [RequirePermission(Permissions.AlertsManage, Permissions.TicketsView, Permissions.DashboardView)]
        public async Task<ActionResult<List<SlaPolicyDto>>> GetSlaPolicies(CancellationToken ct = default)
        {
            return Ok(await _slaAlertService.GetSlaPoliciesAsync(ct));
        }

        [HttpPut("sla-policies")]
        [RequirePermission(Permissions.AlertsManage)]
        public async Task<ActionResult<List<SlaPolicyDto>>> UpdateSlaPolicies([FromBody] UpdateSlaPoliciesRequest request, CancellationToken ct = default)
        {
            if (request?.Policies == null || request.Policies.Count == 0)
                return BadRequest(new { message = "Danh sách chính sách SLA không hợp lệ." });

            var updated = await _slaAlertService.UpdateSlaPoliciesAsync(request.Policies, ct);
            return Ok(updated);
        }

        // ==================== ALERT RULES ====================

        [HttpGet("rules")]
        [RequirePermission(Permissions.AlertsManage, Permissions.DashboardView)]
        public async Task<ActionResult<List<AlertRuleDto>>> GetRules(CancellationToken ct = default)
        {
            return Ok(await _slaAlertService.GetAlertRulesAsync(ct));
        }

        [HttpPost("rules")]
        [RequirePermission(Permissions.AlertsManage)]
        public async Task<ActionResult<AlertRuleDto>> CreateRule([FromBody] AlertRuleUpsertRequest request, CancellationToken ct = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Name))
                return BadRequest(new { message = "Tên quy tắc cảnh báo không được để trống." });

            var created = await _slaAlertService.CreateAlertRuleAsync(request, ct);
            return Ok(created);
        }

        [HttpPut("rules/{id:guid}")]
        [RequirePermission(Permissions.AlertsManage)]
        public async Task<ActionResult<AlertRuleDto>> UpdateRule(Guid id, [FromBody] AlertRuleUpsertRequest request, CancellationToken ct = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Name))
                return BadRequest(new { message = "Tên quy tắc cảnh báo không được để trống." });

            var updated = await _slaAlertService.UpdateAlertRuleAsync(id, request, ct);
            if (updated == null) return NotFound(new { message = "Không tìm thấy quy tắc cảnh báo." });
            return Ok(updated);
        }

        [HttpDelete("rules/{id:guid}")]
        [RequirePermission(Permissions.AlertsManage)]
        public async Task<IActionResult> DeleteRule(Guid id, CancellationToken ct = default)
        {
            var deleted = await _slaAlertService.DeleteAlertRuleAsync(id, ct);
            if (!deleted) return NotFound(new { message = "Không tìm thấy quy tắc cảnh báo." });
            return Ok(new { deleted = true });
        }

        // ==================== ALERT EVENTS ====================

        [HttpGet("events")]
        [RequirePermission(Permissions.AlertsManage, Permissions.DashboardView)]
        public async Task<ActionResult<List<AlertEventDto>>> GetEvents([FromQuery] int limit = 100, CancellationToken ct = default)
        {
            return Ok(await _slaAlertService.GetRecentAlertEventsAsync(limit, ct));
        }

        // ==================== EMAIL OUTBOUND CONFIG ====================

        [HttpGet("email-config")]
        [RequirePermission(Permissions.AlertsManage)]
        public async Task<ActionResult<EmailNotificationConfigDto>> GetEmailConfig(CancellationToken ct = default)
        {
            return Ok(await _notificationDispatcher.GetEmailConfigAsync(ct));
        }

        [HttpPut("email-config")]
        [RequirePermission(Permissions.AlertsManage)]
        public async Task<ActionResult<EmailNotificationConfigDto>> SaveEmailConfig([FromBody] EmailNotificationConfigDto request, CancellationToken ct = default)
        {
            if (request == null) return BadRequest(new { message = "Cấu hình Email không hợp lệ." });
            var saved = await _notificationDispatcher.SaveEmailConfigAsync(request, ct);
            return Ok(saved);
        }

        [HttpPost("email-config/test")]
        [RequirePermission(Permissions.AlertsManage)]
        public async Task<ActionResult<TestEmailResultDto>> SendTestEmail([FromBody] TestEmailRequest? request, CancellationToken ct = default)
        {
            var res = await _notificationDispatcher.SendTestEmailAsync(request?.TargetEmail, ct);
            return Ok(res);
        }

        // ==================== MANUAL RUNNERS ====================

        [HttpPost("run-sla-scan")]
        [RequirePermission(Permissions.AlertsManage)]
        public async Task<IActionResult> RunSlaScanNow(CancellationToken ct = default)
        {
            var summary = await _slaMonitorService.RunScanOnceAsync(ct);
            return Ok(new
            {
                summary.WarningsSent,
                summary.EscalationsTriggered,
                message = $"Đã quét SLA: gửi {summary.WarningsSent} cảnh báo sắp quá hạn và leo thang {summary.EscalationsTriggered} ticket quá hạn."
            });
        }

        [HttpPost("run-reminders")]
        [RequirePermission(Permissions.AlertsManage, Permissions.AssetsManage)]
        public async Task<ActionResult<ReminderRunResultDto>> RunRemindersNow(CancellationToken ct = default)
        {
            var result = await _reminderRunner.RunOnceAsync(ct);
            return Ok(result);
        }
    }
}
