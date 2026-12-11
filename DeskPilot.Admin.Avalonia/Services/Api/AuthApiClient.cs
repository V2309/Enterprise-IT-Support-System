using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Services.Api;

public sealed class AuthApiClient : ApiClientBase
{
    public AuthApiClient(HttpClient http, JsonSerializerOptions? jsonOptions = null)
        : base(http, jsonOptions) { }

    public Task<(bool Success, string? ErrorMessage, LoginResponse? Data)> LoginAsync(LoginRequest req, CancellationToken ct = default)
        => PostJsonAsync<LoginRequest, LoginResponse>("api/auth/login", req, ct);

    public Task<(bool Success, string? ErrorMessage, object? Data)> ChangePasswordAsync(ChangePasswordRequest req, CancellationToken ct = default)
        => PostJsonAsync<ChangePasswordRequest, object>("api/auth/change-password", req, ct);

    public Task<List<PermissionDefinitionDto>> GetPermissionsAsync(CancellationToken ct = default)
        => GetListAsync<PermissionDefinitionDto>("api/auth/permissions", ct);

    public Task<List<UserDto>> GetUsersAsync(CancellationToken ct = default)
        => GetListAsync<UserDto>("api/users", ct);

    public Task<(bool Success, string? ErrorMessage, UserDto? Data)> CreateUserAsync(CreateUserRequest req, CancellationToken ct = default)
        => PostJsonAsync<CreateUserRequest, UserDto>("api/users", req, ct);

    public Task<(bool Success, string? ErrorMessage, UserDto? Data)> UpdateUserAsync(Guid id, UpdateUserRequest req, CancellationToken ct = default)
        => PutJsonAsync<UpdateUserRequest, UserDto>($"api/users/{id}", req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteUserAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"api/users/{id}", ct);

    public Task<List<RoleDto>> GetRolesAsync(CancellationToken ct = default)
        => GetListAsync<RoleDto>("api/roles", ct);

    public Task<(bool Success, string? ErrorMessage, RoleDto? Data)> CreateRoleAsync(RoleUpsertRequest req, CancellationToken ct = default)
        => PostJsonAsync<RoleUpsertRequest, RoleDto>("api/roles", req, ct);

    public Task<(bool Success, string? ErrorMessage, RoleDto? Data)> UpdateRoleAsync(Guid id, RoleUpsertRequest req, CancellationToken ct = default)
        => PutJsonAsync<RoleUpsertRequest, RoleDto>($"api/roles/{id}", req, ct);

    public Task<(bool Success, string? ErrorMessage)> DeleteRoleAsync(Guid id, CancellationToken ct = default)
        => DeleteAsync($"api/roles/{id}", ct);
}
