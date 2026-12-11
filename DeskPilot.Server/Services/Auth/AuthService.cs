using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Security;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskPilot.Server.Services.Auth
{
    public class AuthService : IAuthService
    {
        private readonly AppDbContext _db;
        private readonly JwtTokenService _jwt;
        private readonly ApiKeyOptions _authOptions;
        private readonly ILogger<AuthService> _logger;

        public AuthService(
            AppDbContext db,
            JwtTokenService jwt,
            IOptions<ApiKeyOptions> authOptions,
            ILogger<AuthService> logger)
        {
            _db = db;
            _jwt = jwt;
            _authOptions = authOptions.Value;
            _logger = logger;
        }

        public async Task SeedDefaultsAsync(CancellationToken ct = default)
        {
            // 1. Đảm bảo 2 vai trò hệ thống luôn tồn tại
            var systemRoles = new[]
            {
                (Name: Permissions.SystemRoles.SuperAdmin, Description: "Toàn quyền quản trị hệ thống, tài khoản và phân quyền", Perms: Permissions.SuperAdminDefaults),
                (Name: Permissions.SystemRoles.Technician, Description: "Kỹ thuật viên IT: xử lý sự cố, điều khiển từ xa, quản lý tài sản và AI Copilot", Perms: Permissions.TechnicianDefaults)
            };

            var existingRoles = await _db.Roles.ToListAsync(ct);

            // Dọn vai trò hệ thống Auditor cũ nếu từng được seed trước đó
            var legacyAuditor = existingRoles.FirstOrDefault(r =>
                r.IsSystem && string.Equals(r.Name, "Auditor", StringComparison.OrdinalIgnoreCase));
            if (legacyAuditor != null)
            {
                _db.Roles.Remove(legacyAuditor);
                existingRoles.Remove(legacyAuditor);
            }

            var roleByName = existingRoles.ToDictionary(r => r.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var def in systemRoles)
            {
                if (!roleByName.TryGetValue(def.Name, out var role))
                {
                    role = new Role
                    {
                        Id = Guid.NewGuid(),
                        Name = def.Name,
                        Description = def.Description,
                        PermissionsJson = JsonSerializer.Serialize(def.Perms),
                        IsSystem = true,
                        CreatedAt = DateTime.UtcNow
                    };
                    _db.Roles.Add(role);
                    roleByName[def.Name] = role;
                }
                else if (string.Equals(role.Name, Permissions.SystemRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase))
                {
                    // Đảm bảo vai trò SuperAdmin tự nhận thêm các quyền mới khi nâng cấp hệ thống
                    var currentPerms = ParsePermissions(role.PermissionsJson);
                    var missing = def.Perms.Where(p => !currentPerms.Contains(p, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (missing.Count > 0)
                    {
                        currentPerms.AddRange(missing);
                        role.PermissionsJson = JsonSerializer.Serialize(Permissions.Sanitize(currentPerms));
                    }
                }
                else if (string.Equals(role.Name, Permissions.SystemRoles.Technician, StringComparison.OrdinalIgnoreCase))
                {
                    var currentPerms = ParsePermissions(role.PermissionsJson);
                    if (!currentPerms.Contains(Permissions.AlertsManage, StringComparer.OrdinalIgnoreCase))
                    {
                        currentPerms.Add(Permissions.AlertsManage);
                        role.PermissionsJson = JsonSerializer.Serialize(Permissions.Sanitize(currentPerms));
                    }
                }
            }

            await _db.SaveChangesAsync(ct);

            // 2. Tạo tài khoản SuperAdmin mặc định nếu bảng users đang trống
            if (!await _db.Users.AnyAsync(ct))
            {
                var username = string.IsNullOrWhiteSpace(_authOptions.DefaultAdminUsername) ? "admin" : _authOptions.DefaultAdminUsername.Trim();
                var password = string.IsNullOrWhiteSpace(_authOptions.DefaultAdminPassword) ? "Admin@123" : _authOptions.DefaultAdminPassword;
                var fullName = string.IsNullOrWhiteSpace(_authOptions.DefaultAdminFullName) ? "Quản trị hệ thống" : _authOptions.DefaultAdminFullName.Trim();

                var adminUser = new User
                {
                    Id = Guid.NewGuid(),
                    Username = username,
                    FullName = fullName,
                    Email = "admin@deskpilot.local",
                    PasswordHash = PasswordHasher.Hash(password),
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };

                _db.Users.Add(adminUser);
                _db.UserRoles.Add(new UserRole
                {
                    UserId = adminUser.Id,
                    RoleId = roleByName[Permissions.SystemRoles.SuperAdmin].Id,
                    AssignedAt = DateTime.UtcNow
                });

                await _db.SaveChangesAsync(ct);
                _logger.LogWarning(
                    "[RBAC] Đã khởi tạo tài khoản SuperAdmin mặc định '{Username}'. Hãy đổi mật khẩu ngay sau khi đăng nhập lần đầu!",
                    username);
            }
        }

        public async Task<(bool Success, string? ErrorMessage, LoginResponse? Response)> LoginAsync(LoginRequest request, CancellationToken ct = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
                return (false, "Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu.", null);

            var normalized = request.Username.Trim().ToLowerInvariant();
            var user = await _db.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Username.ToLower() == normalized, ct);

            if (user == null || !PasswordHasher.Verify(request.Password, user.PasswordHash))
                return (false, "Tên đăng nhập hoặc mật khẩu không chính xác.", null);

            if (!user.IsActive)
                return (false, "Tài khoản này đã bị khóa. Vui lòng liên hệ SuperAdmin.", null);

            user.LastLoginAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);

            var dto = ToUserDto(user);
            var (token, expiresAtUtc) = _jwt.CreateToken(user.Id, user.Username, user.FullName, dto.Roles, dto.Permissions);

            return (true, null, new LoginResponse
            {
                AccessToken = token,
                ExpiresAtUtc = expiresAtUtc,
                User = dto
            });
        }

        public async Task<UserDto?> GetUserByIdAsync(Guid userId, CancellationToken ct = default)
        {
            var user = await _db.Users
                .AsNoTracking()
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Id == userId, ct);

            return user == null ? null : ToUserDto(user);
        }

        public async Task<(bool Success, string? ErrorMessage)> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.CurrentPassword) || string.IsNullOrWhiteSpace(request.NewPassword))
                return (false, "Vui lòng nhập mật khẩu hiện tại và mật khẩu mới.");

            if (request.NewPassword.Length < 6)
                return (false, "Mật khẩu mới phải có ít nhất 6 ký tự.");

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user == null) return (false, "Không tìm thấy tài khoản.");

            if (!PasswordHasher.Verify(request.CurrentPassword, user.PasswordHash))
                return (false, "Mật khẩu hiện tại không đúng.");

            user.PasswordHash = PasswordHasher.Hash(request.NewPassword);
            await _db.SaveChangesAsync(ct);
            return (true, null);
        }

        // ==================== USERS ====================

        public async Task<List<UserDto>> GetUsersAsync(CancellationToken ct = default)
        {
            var users = await _db.Users
                .AsNoTracking()
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .OrderBy(u => u.Username)
                .ToListAsync(ct);

            return users.Select(ToUserDto).ToList();
        }

        public async Task<(bool Success, string? ErrorMessage, UserDto? Data)> CreateUserAsync(CreateUserRequest request, CancellationToken ct = default)
        {
            if (request == null) return (false, "Dữ liệu không hợp lệ.", null);

            var username = (request.Username ?? string.Empty).Trim();
            var fullName = (request.FullName ?? string.Empty).Trim();
            var email = (request.Email ?? string.Empty).Trim();

            if (username.Length < 3 || username.Length > 64)
                return (false, "Tên đăng nhập phải từ 3 đến 64 ký tự.", null);

            if (string.IsNullOrWhiteSpace(fullName))
                return (false, "Họ tên không được để trống.", null);

            if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 6)
                return (false, "Mật khẩu phải có ít nhất 6 ký tự.", null);

            var exists = await _db.Users.AnyAsync(u => u.Username.ToLower() == username.ToLower(), ct);
            if (exists)
                return (false, $"Tên đăng nhập '{username}' đã tồn tại.", null);

            var roleIds = (request.RoleIds ?? new List<Guid>()).Distinct().ToList();
            var roles = roleIds.Count > 0
                ? await _db.Roles.Where(r => roleIds.Contains(r.Id)).ToListAsync(ct)
                : new List<Role>();

            if (roleIds.Count > 0 && roles.Count != roleIds.Count)
                return (false, "Một hoặc nhiều vai trò được chọn không tồn tại.", null);

            var user = new User
            {
                Id = Guid.NewGuid(),
                Username = username,
                FullName = fullName,
                Email = email,
                PasswordHash = PasswordHasher.Hash(request.Password),
                SpecialtiesJson = JsonSerializer.Serialize(TicketCategories.SanitizeList(request.Specialties)),
                IsActive = request.IsActive,
                CreatedAt = DateTime.UtcNow
            };

            foreach (var role in roles)
            {
                user.UserRoles.Add(new UserRole
                {
                    UserId = user.Id,
                    RoleId = role.Id,
                    Role = role,
                    AssignedAt = DateTime.UtcNow
                });
            }

            _db.Users.Add(user);
            await _db.SaveChangesAsync(ct);

            return (true, null, ToUserDto(user));
        }

        public async Task<(bool Success, string? ErrorMessage, UserDto? Data)> UpdateUserAsync(Guid id, UpdateUserRequest request, CancellationToken ct = default)
        {
            if (request == null) return (false, "Dữ liệu không hợp lệ.", null);

            var user = await _db.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Id == id, ct);

            if (user == null)
                return (false, "Không tìm thấy tài khoản.", null);

            var fullName = (request.FullName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(fullName))
                return (false, "Họ tên không được để trống.", null);

            var newRoleIds = (request.RoleIds ?? new List<Guid>()).Distinct().ToList();
            var newRoles = newRoleIds.Count > 0
                ? await _db.Roles.Where(r => newRoleIds.Contains(r.Id)).ToListAsync(ct)
                : new List<Role>();

            if (newRoleIds.Count > 0 && newRoles.Count != newRoleIds.Count)
                return (false, "Một hoặc nhiều vai trò được chọn không tồn tại.", null);

            // Chặn việc khóa hoặc gỡ quyền SuperAdmin khỏi SuperAdmin hoạt động cuối cùng
            var wasSuperAdmin = user.IsActive && user.UserRoles.Any(ur =>
                string.Equals(ur.Role?.Name, Permissions.SystemRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase));
            var willBeSuperAdmin = request.IsActive && newRoles.Any(r =>
                string.Equals(r.Name, Permissions.SystemRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase));

            if (wasSuperAdmin && !willBeSuperAdmin)
            {
                var otherSuperAdmins = await CountOtherActiveSuperAdminsAsync(user.Id, ct);
                if (otherSuperAdmins == 0)
                    return (false, "Không thể khóa hoặc gỡ vai trò SuperAdmin của tài khoản quản trị cuối cùng.", null);
            }

            user.FullName = fullName;
            user.Email = (request.Email ?? string.Empty).Trim();
            user.SpecialtiesJson = JsonSerializer.Serialize(TicketCategories.SanitizeList(request.Specialties));
            user.IsActive = request.IsActive;

            if (!string.IsNullOrWhiteSpace(request.NewPassword))
            {
                if (request.NewPassword.Length < 6)
                    return (false, "Mật khẩu mới phải có ít nhất 6 ký tự.", null);
                user.PasswordHash = PasswordHasher.Hash(request.NewPassword);
            }

            // Đồng bộ danh sách vai trò
            _db.UserRoles.RemoveRange(user.UserRoles);
            user.UserRoles.Clear();
            foreach (var role in newRoles)
            {
                user.UserRoles.Add(new UserRole
                {
                    UserId = user.Id,
                    RoleId = role.Id,
                    Role = role,
                    AssignedAt = DateTime.UtcNow
                });
            }

            await _db.SaveChangesAsync(ct);
            return (true, null, ToUserDto(user));
        }

        public async Task<(bool Success, string? ErrorMessage)> DeleteUserAsync(Guid id, Guid? actingUserId = null, CancellationToken ct = default)
        {
            if (actingUserId.HasValue && actingUserId.Value == id)
                return (false, "Bạn không thể tự xóa chính tài khoản đang đăng nhập.");

            var user = await _db.Users
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .FirstOrDefaultAsync(u => u.Id == id, ct);

            if (user == null)
                return (false, "Không tìm thấy tài khoản.");

            var isSuperAdmin = user.IsActive && user.UserRoles.Any(ur =>
                string.Equals(ur.Role?.Name, Permissions.SystemRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase));
            if (isSuperAdmin && await CountOtherActiveSuperAdminsAsync(user.Id, ct) == 0)
                return (false, "Không thể xóa tài khoản SuperAdmin cuối cùng của hệ thống.");

            _db.Users.Remove(user);
            await _db.SaveChangesAsync(ct);
            return (true, null);
        }

        // ==================== ROLES ====================

        public async Task<List<RoleDto>> GetRolesAsync(CancellationToken ct = default)
        {
            var roles = await _db.Roles
                .AsNoTracking()
                .Include(r => r.UserRoles)
                .OrderByDescending(r => r.IsSystem)
                .ThenBy(r => r.Name)
                .ToListAsync(ct);

            return roles.Select(ToRoleDto).ToList();
        }

        public async Task<(bool Success, string? ErrorMessage, RoleDto? Data)> CreateRoleAsync(RoleUpsertRequest request, CancellationToken ct = default)
        {
            if (request == null) return (false, "Dữ liệu không hợp lệ.", null);

            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length < 2 || name.Length > 64)
                return (false, "Tên vai trò phải từ 2 đến 64 ký tự.", null);

            var exists = await _db.Roles.AnyAsync(r => r.Name.ToLower() == name.ToLower(), ct);
            if (exists)
                return (false, $"Vai trò '{name}' đã tồn tại.", null);

            var sanitizedPerms = Permissions.Sanitize(request.Permissions);

            var role = new Role
            {
                Id = Guid.NewGuid(),
                Name = name,
                Description = (request.Description ?? string.Empty).Trim(),
                PermissionsJson = JsonSerializer.Serialize(sanitizedPerms),
                IsSystem = false,
                CreatedAt = DateTime.UtcNow
            };

            _db.Roles.Add(role);
            await _db.SaveChangesAsync(ct);
            return (true, null, ToRoleDto(role));
        }

        public async Task<(bool Success, string? ErrorMessage, RoleDto? Data)> UpdateRoleAsync(Guid id, RoleUpsertRequest request, CancellationToken ct = default)
        {
            if (request == null) return (false, "Dữ liệu không hợp lệ.", null);

            var role = await _db.Roles
                .Include(r => r.UserRoles)
                .FirstOrDefaultAsync(r => r.Id == id, ct);

            if (role == null)
                return (false, "Không tìm thấy vai trò.", null);

            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length < 2 || name.Length > 64)
                return (false, "Tên vai trò phải từ 2 đến 64 ký tự.", null);

            if (role.IsSystem && !string.Equals(role.Name, name, StringComparison.OrdinalIgnoreCase))
                return (false, "Không được đổi tên vai trò hệ thống mặc định.", null);

            var dup = await _db.Roles.AnyAsync(r => r.Id != id && r.Name.ToLower() == name.ToLower(), ct);
            if (dup)
                return (false, $"Tên vai trò '{name}' đã được sử dụng.", null);

            var sanitizedPerms = Permissions.Sanitize(request.Permissions);
            if (string.Equals(role.Name, Permissions.SystemRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase))
            {
                // Luôn đảm bảo SuperAdmin giữ quyền quản lý user & role để không tự khóa hệ thống
                if (!sanitizedPerms.Contains(Permissions.UsersManage, StringComparer.OrdinalIgnoreCase))
                    sanitizedPerms.Add(Permissions.UsersManage);
                if (!sanitizedPerms.Contains(Permissions.RolesManage, StringComparer.OrdinalIgnoreCase))
                    sanitizedPerms.Add(Permissions.RolesManage);
            }

            role.Name = role.IsSystem ? role.Name : name;
            role.Description = (request.Description ?? string.Empty).Trim();
            role.PermissionsJson = JsonSerializer.Serialize(sanitizedPerms);

            await _db.SaveChangesAsync(ct);
            return (true, null, ToRoleDto(role));
        }

        public async Task<(bool Success, string? ErrorMessage)> DeleteRoleAsync(Guid id, CancellationToken ct = default)
        {
            var role = await _db.Roles
                .Include(r => r.UserRoles)
                .FirstOrDefaultAsync(r => r.Id == id, ct);

            if (role == null)
                return (false, "Không tìm thấy vai trò.");

            if (role.IsSystem)
                return (false, $"Không thể xóa vai trò mặc định '{role.Name}'.");

            _db.Roles.Remove(role);
            await _db.SaveChangesAsync(ct);
            return (true, null);
        }

        public List<PermissionDefinitionDto> GetPermissionDefinitions() =>
            Permissions.AllDefinitions.Select(p => new PermissionDefinitionDto
            {
                Code = p.Code,
                Name = p.Name,
                Group = p.Group,
                Description = p.Description
            }).ToList();

        // ==================== HELPERS ====================

        private async Task<int> CountOtherActiveSuperAdminsAsync(Guid excludeUserId, CancellationToken ct)
        {
            return await _db.Users
                .Where(u => u.Id != excludeUserId && u.IsActive)
                .Where(u => u.UserRoles.Any(ur => ur.Role.Name == Permissions.SystemRoles.SuperAdmin))
                .CountAsync(ct);
        }

        internal static List<string> ParsePermissions(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<string>();
            try
            {
                var list = JsonSerializer.Deserialize<List<string>>(json);
                return Permissions.Sanitize(list);
            }
            catch
            {
                return new List<string>();
            }
        }

        internal static List<string> ParseSpecialties(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<string>();
            try
            {
                var list = JsonSerializer.Deserialize<List<string>>(json);
                return TicketCategories.SanitizeList(list);
            }
            catch
            {
                return new List<string>();
            }
        }

        private static UserDto ToUserDto(User u)
        {
            var roles = u.UserRoles
                .Where(ur => ur.Role != null)
                .Select(ur => ur.Role)
                .OrderByDescending(r => r.IsSystem)
                .ThenBy(r => r.Name)
                .ToList();

            var mergedPerms = roles
                .SelectMany(r => ParsePermissions(r.PermissionsJson))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new UserDto
            {
                Id = u.Id,
                Username = u.Username,
                FullName = u.FullName,
                Email = u.Email,
                IsActive = u.IsActive,
                CreatedAt = u.CreatedAt,
                LastLoginAt = u.LastLoginAt,
                RoleIds = roles.Select(r => r.Id).ToList(),
                Roles = roles.Select(r => r.Name).ToList(),
                Permissions = mergedPerms,
                Specialties = ParseSpecialties(u.SpecialtiesJson)
            };
        }

        private static RoleDto ToRoleDto(Role r) => new()
        {
            Id = r.Id,
            Name = r.Name,
            Description = r.Description,
            IsSystem = r.IsSystem,
            Permissions = ParsePermissions(r.PermissionsJson),
            UserCount = r.UserRoles?.Count ?? 0,
            CreatedAt = r.CreatedAt
        };
    }
}
