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
    public class TicketsController : ControllerBase
    {
        private readonly ITicketService _ticketService;
        private readonly IHubContext<SupportHub> _hubContext;

        public TicketsController(ITicketService ticketService, IHubContext<SupportHub> hubContext)
        {
            _ticketService = ticketService;
            _hubContext = hubContext;
        }

        // GET api/tickets/active
        [HttpGet("active")]
        [RequirePermission(Permissions.TicketsView, Permissions.DashboardView)]
        public async Task<ActionResult<List<TicketDto>>> GetActive(CancellationToken ct = default)
        {
            var tickets = await _ticketService.GetActiveAsync(ct);
            return Ok(tickets);
        }

        // GET api/tickets/csat?days=30
        [HttpGet("csat")]
        [RequirePermission(Permissions.TicketsView, Permissions.DashboardView)]
        public async Task<ActionResult<CsatSummaryDto>> GetCsatSummary([FromQuery] int days = 30, CancellationToken ct = default)
        {
            var summary = await _ticketService.GetCsatSummaryAsync(days, ct);
            return Ok(summary);
        }

        // POST api/tickets/{id}/assign
        [HttpPost("{id:int}/assign")]
        [RequirePermission(Permissions.TicketsManage)]
        public async Task<ActionResult<TicketDto>> Assign(int id, [FromBody] AssignTicketRequest request, CancellationToken ct = default)
        {
            var updated = await _ticketService.AssignAsync(id, request?.AssignedToUserId, ct);
            if (updated == null)
            {
                return NotFound(new { message = $"Không tìm thấy Ticket #{id} hoặc người được gán." });
            }

            await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                .SendAsync("ReceiveTicketUpdated", updated, cancellationToken: ct);

            return Ok(updated);
        }

        // PUT api/tickets/{id}/triage
        [HttpPut("{id:int}/triage")]
        [RequirePermission(Permissions.TicketsManage)]
        public async Task<ActionResult<TicketDto>> UpdateTriage(int id, [FromBody] UpdateTicketTriageRequest request, CancellationToken ct = default)
        {
            if (request == null) return BadRequest(new { message = "Dữ liệu phân loại không hợp lệ." });

            var updated = await _ticketService.UpdateTriageAsync(id, request, ct);
            if (updated == null)
            {
                return NotFound(new { message = $"Không tìm thấy Ticket #{id}." });
            }

            await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                .SendAsync("ReceiveTicketUpdated", updated, cancellationToken: ct);

            return Ok(updated);
        }

        // POST api/tickets/{id}/resolve
        [HttpPost("{id:int}/resolve")]
        [RequirePermission(Permissions.TicketsManage)]
        public async Task<ActionResult<ActionLogDto>> Resolve(int id, CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            var ticketInfo = await _ticketService.GetByIdAsync(id, ct);
            var log = await _ticketService.ResolveAsync(id, auth.OperatorName, auth.UserId, ct);
            if (log == null)
            {
                return NotFound(new { message = $"Ticket #{id} không tồn tại hoặc đã được giải quyết." });
            }

            // Đồng bộ sang các client SignalR Admin Dashboard
            var admins = _hubContext.Clients.Group(SupportHub.AdminsGroup);
            await admins.SendAsync("TicketResolved", id, cancellationToken: ct);
            await admins.SendAsync("ReceiveNewActionLog", log, cancellationToken: ct);

            // Gửi thông báo đóng phiếu xuống máy trạm để hiện đánh giá CSAT 1–5 sao
            var targetMachine = ticketInfo?.MachineName ?? log.TargetMachine;
            if (!string.IsNullOrWhiteSpace(targetMachine))
            {
                var closedNotice = new TicketClosedNotificationDto
                {
                    TicketId = id,
                    MachineName = targetMachine,
                    Description = ticketInfo?.Description ?? log.CommandName,
                    ResolvedByName = auth.OperatorName,
                    ResolvedAtUtc = DateTime.UtcNow
                };
                await _hubContext.Clients.Group(SupportHub.MachineGroup(targetMachine))
                    .SendAsync("TicketClosedForRating", closedNotice, cancellationToken: ct);
            }

            return Ok(log);
        }

        // POST api/tickets/{id}/read
        [HttpPost("{id:int}/read")]
        [RequirePermission(Permissions.TicketsManage)]
        public async Task<IActionResult> MarkAsRead(int id, CancellationToken ct = default)
        {
            var updated = await _ticketService.MarkAsReadAsync(id, ct);
            if (!updated)
            {
                return NotFound(new { message = $"Ticket #{id} không tồn tại." });
            }

            await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                .SendAsync("TicketMarkedRead", id, cancellationToken: ct);

            return Ok(new { id, isRead = true });
        }

        // POST api/tickets/read-all
        [HttpPost("read-all")]
        [RequirePermission(Permissions.TicketsManage)]
        public async Task<IActionResult> MarkAllAsRead(CancellationToken ct = default)
        {
            var count = await _ticketService.MarkAllAsReadAsync(ct);

            await _hubContext.Clients.Group(SupportHub.AdminsGroup)
                .SendAsync("AllTicketsMarkedRead", cancellationToken: ct);

            return Ok(new { updated = count });
        }
    }
}
