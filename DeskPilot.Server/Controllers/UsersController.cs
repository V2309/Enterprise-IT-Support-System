using DeskPilot.Server.Security;
using DeskPilot.Server.Services.Auth;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.Mvc;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/users")]
    [RequirePermission(Permissions.UsersManage)]
    public class UsersController : ControllerBase
    {
        private readonly IAuthService _authService;

        public UsersController(IAuthService authService)
        {
            _authService = authService;
        }

        [HttpGet]
        public async Task<ActionResult<List<UserDto>>> GetAll(CancellationToken ct = default)
        {
            var users = await _authService.GetUsersAsync(ct);
            return Ok(users);
        }

        [HttpPost]
        public async Task<ActionResult<UserDto>> Create([FromBody] CreateUserRequest request, CancellationToken ct = default)
        {
            var (success, error, data) = await _authService.CreateUserAsync(request, ct);
            if (!success || data == null)
            {
                return BadRequest(new { message = error ?? "Không thể tạo tài khoản." });
            }

            return CreatedAtAction(nameof(GetAll), new { id = data.Id }, data);
        }

        [HttpPut("{id:guid}")]
        public async Task<ActionResult<UserDto>> Update(Guid id, [FromBody] UpdateUserRequest request, CancellationToken ct = default)
        {
            var (success, error, data) = await _authService.UpdateUserAsync(id, request, ct);
            if (!success || data == null)
            {
                return BadRequest(new { message = error ?? "Không thể cập nhật tài khoản." });
            }

            return Ok(data);
        }

        [HttpDelete("{id:guid}")]
        public async Task<IActionResult> Delete(Guid id, CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            var (success, error) = await _authService.DeleteUserAsync(id, auth.UserId, ct);
            if (!success)
            {
                return BadRequest(new { message = error ?? "Không thể xóa tài khoản." });
            }

            return NoContent();
        }
    }
}
