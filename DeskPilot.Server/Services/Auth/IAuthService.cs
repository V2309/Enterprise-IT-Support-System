using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Auth
{
    public interface IAuthService
    {
        Task SeedDefaultsAsync(CancellationToken ct = default);

        Task<(bool Success, string? ErrorMessage, LoginResponse? Response)> LoginAsync(LoginRequest request, CancellationToken ct = default);
        Task<UserDto?> GetUserByIdAsync(Guid userId, CancellationToken ct = default);
        Task<(bool Success, string? ErrorMessage)> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct = default);

        Task<List<UserDto>> GetUsersAsync(CancellationToken ct = default);
        Task<(bool Success, string? ErrorMessage, UserDto? Data)> CreateUserAsync(CreateUserRequest request, CancellationToken ct = default);
        Task<(bool Success, string? ErrorMessage, UserDto? Data)> UpdateUserAsync(Guid id, UpdateUserRequest request, CancellationToken ct = default);
        Task<(bool Success, string? ErrorMessage)> DeleteUserAsync(Guid id, Guid? actingUserId = null, CancellationToken ct = default);

        Task<List<RoleDto>> GetRolesAsync(CancellationToken ct = default);
        Task<(bool Success, string? ErrorMessage, RoleDto? Data)> CreateRoleAsync(RoleUpsertRequest request, CancellationToken ct = default);
        Task<(bool Success, string? ErrorMessage, RoleDto? Data)> UpdateRoleAsync(Guid id, RoleUpsertRequest request, CancellationToken ct = default);
        Task<(bool Success, string? ErrorMessage)> DeleteRoleAsync(Guid id, CancellationToken ct = default);

        List<PermissionDefinitionDto> GetPermissionDefinitions();
    }
}
