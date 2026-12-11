using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskPilot.Shared.DTO
{
    public class LoginRequest
    {
        public string Username { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class LoginResponse
    {
        public string AccessToken { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
        public UserDto User { get; set; } = new();
    }

    public class ChangePasswordRequest
    {
        public string CurrentPassword { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
    }

    public class UserDto
    {
        public Guid Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public List<Guid> RoleIds { get; set; } = new();
        public List<string> Roles { get; set; } = new();
        public List<string> Permissions { get; set; } = new();
        public List<string> Specialties { get; set; } = new();

        private DateTime _createdAt = DateTime.UtcNow;
        public DateTime CreatedAt
        {
            get => _createdAt.Kind == DateTimeKind.Utc ? _createdAt.ToLocalTime() : _createdAt;
            set => _createdAt = value;
        }

        private DateTime? _lastLoginAt;
        public DateTime? LastLoginAt
        {
            get => _lastLoginAt.HasValue && _lastLoginAt.Value.Kind == DateTimeKind.Utc
                ? _lastLoginAt.Value.ToLocalTime()
                : _lastLoginAt;
            set => _lastLoginAt = value;
        }

        public string RolesDisplay => Roles.Count > 0 ? string.Join(", ", Roles) : "Chưa gán vai trò";
        public string SpecialtiesDisplay => Specialties.Count > 0
            ? string.Join(", ", Specialties.Select(TicketCategories.GetDisplayName))
            : "Tổng quát";
        public string StatusDisplay => IsActive ? "Hoạt động" : "Đã khóa";
        public string LastLoginDisplay => LastLoginAt.HasValue ? LastLoginAt.Value.ToString("dd/MM/yyyy HH:mm") : "Chưa đăng nhập";
        public bool HasPermission(string permissionCode) =>
            Permissions.Any(p => string.Equals(p, permissionCode, StringComparison.OrdinalIgnoreCase));
    }

    public class CreateUserRequest
    {
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public List<Guid> RoleIds { get; set; } = new();
        public List<string> Specialties { get; set; } = new();
    }

    public class UpdateUserRequest
    {
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public string? NewPassword { get; set; }
        public List<Guid> RoleIds { get; set; } = new();
        public List<string> Specialties { get; set; } = new();
    }

    public class RoleDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool IsSystem { get; set; }
        public List<string> Permissions { get; set; } = new();
        public int UserCount { get; set; }

        private DateTime _createdAt = DateTime.UtcNow;
        public DateTime CreatedAt
        {
            get => _createdAt.Kind == DateTimeKind.Utc ? _createdAt.ToLocalTime() : _createdAt;
            set => _createdAt = value;
        }

        public string PermissionsCountDisplay => $"{Permissions.Count} quyền";
        public string TypeDisplay => IsSystem ? "Mặc định" : "Tùy chỉnh";
    }

    public class RoleUpsertRequest
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public List<string> Permissions { get; set; } = new();
    }

    public class PermissionDefinitionDto
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Group { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }

    public class AssignTicketRequest
    {
        public Guid? AssignedToUserId { get; set; }
    }
}
