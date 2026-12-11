using DeskPilot.Server.Security;
using DeskPilot.Server.Services.Auth;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.Mvc;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/roles")]
    public class RolesController : ControllerBase
    {
        private readonly IAuthService _authService;

        public RolesController(IAuthService authService)
        {
            _authService = authService;
        }

        [HttpGet]
        [RequirePermission(Permissions.RolesManage, Permissions.UsersManage)]
        public async Task<ActionResult<List<RoleDto>>> GetAll(CancellationToken ct = default)
        {
            var roles = await _authService.GetRolesAsync(ct);
            return Ok(roles);
        }

        [HttpPost]
        [RequirePermission(Permissions.RolesManage)]
        public async Task<ActionResult<RoleDto>> Create([FromBody] RoleUpsertRequest request, CancellationToken ct = default)
        {
            var (success, error, data) = await _authService.CreateRoleAsync(request, ct);
            if (!success || data == null)
            {
                return BadRequest(new { message = error ?? "Không thể tạo vai trò." });
            }

            return CreatedAtAction(nameof(GetAll), new { id = data.Id }, data);
        }

        [HttpPut("{id:guid}")]
        [RequirePermission(Permissions.RolesManage)]
        public async Task<ActionResult<RoleDto>> Update(Guid id, [FromBody] RoleUpsertRequest request, CancellationToken ct = default)
        {
            var (success, error, data) = await _authService.UpdateRoleAsync(id, request, ct);
            if (!success || data == null)
            {
                return BadRequest(new { message = error ?? "Không thể cập nhật vai trò." });
            }

            return Ok(data);
        }

        [HttpDelete("{id:guid}")]
        [RequirePermission(Permissions.RolesManage)]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct = default)
        {
            var (success, error) = await _authService.DeleteRoleAsync(id, ct);
            if (!success)
            {
                return BadRequest(new { message = error ?? "Không thể xóa vai trò." });
            }

            return NoContent();
        }
    }
}
