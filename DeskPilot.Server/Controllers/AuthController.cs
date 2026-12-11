using DeskPilot.Server.Security;
using DeskPilot.Server.Services.Auth;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.Mvc;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;

        public AuthController(IAuthService authService)
        {
            _authService = authService;
        }

        // POST api/auth/login
        [HttpPost("login")]
        [AllowPublicPortal]
        public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request, CancellationToken ct = default)
        {
            var (success, error, response) = await _authService.LoginAsync(request, ct);
            if (!success || response == null)
            {
                return Unauthorized(new { message = error ?? "Đăng nhập thất bại." });
            }

            return Ok(response);
        }

        // GET api/auth/me
        [HttpGet("me")]
        public async Task<ActionResult<UserDto>> Me(CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            if (auth.UserId.HasValue)
            {
                var user = await _authService.GetUserByIdAsync(auth.UserId.Value, ct);
                if (user == null)
                    return Unauthorized(new { message = "Tài khoản không còn tồn tại." });
                return Ok(user);
            }

            // Phiên AdminApiKey tương thích ngược
            return Ok(new UserDto
            {
                Id = Guid.Empty,
                Username = "api-key-admin",
                FullName = auth.OperatorName,
                Email = "",
                IsActive = true,
                Roles = auth.Roles.ToList(),
                Permissions = auth.Permissions.ToList()
            });
        }

        // POST api/auth/change-password
        [HttpPost("change-password")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            if (!auth.UserId.HasValue)
            {
                return BadRequest(new { message = "Chức năng đổi mật khẩu chỉ áp dụng cho tài khoản đăng nhập bằng JWT." });
            }

            var (success, error) = await _authService.ChangePasswordAsync(auth.UserId.Value, request, ct);
            if (!success)
            {
                return BadRequest(new { message = error });
            }

            return Ok(new { message = "Đổi mật khẩu thành công." });
        }

        // GET api/auth/permissions
        [HttpGet("permissions")]
        public ActionResult<List<PermissionDefinitionDto>> GetPermissions()
        {
            return Ok(_authService.GetPermissionDefinitions());
        }
    }
}
