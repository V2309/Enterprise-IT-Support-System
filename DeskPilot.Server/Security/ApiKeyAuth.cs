using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using DeskPilot.Shared;
using DeskPilot.Shared.Security;

namespace DeskPilot.Server.Security
{
    public enum ClientRole
    {
        None,
        Admin,
        Agent
    }

    // Cấu hình khóa API (đọc từ section "Auth" - KHÔNG commit giá trị thật vào git)
    public class ApiKeyOptions
    {
        public const string SectionName = "Auth";

        // Khóa dành cho ứng dụng IT Admin (tương thích ngược / script tự động)
        public string AdminApiKey { get; set; } = string.Empty;

        // Khóa dành cho Agent cài trên máy trạm (chỉ gửi heartbeat, ticket, báo kết quả lệnh)
        public string AgentApiKey { get; set; } = string.Empty;

        // Tài khoản SuperAdmin khởi tạo mặc định khi bảng users còn trống
        public string DefaultAdminUsername { get; set; } = "admin";
        public string DefaultAdminPassword { get; set; } = "Admin@123";
        public string DefaultAdminFullName { get; set; } = "Quản trị hệ thống";
    }

    /// <summary>
    /// Ngữ cảnh người dùng đã xác thực cho từng HTTP request / kết nối SignalR.
    /// </summary>
    public sealed class AuthRequestContext
    {
        public const string HttpContextItemKey = "DeskPilot.AuthContext";

        public ClientRole ClientRole { get; init; } = ClientRole.None;
        public Guid? UserId { get; init; }
        public string Username { get; init; } = string.Empty;
        public string OperatorName { get; init; } = "IT Admin";
        public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();
        public IReadOnlySet<string> Permissions { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool IsJwtAuthenticated => UserId.HasValue;

        public bool HasAnyPermission(params string[] requiredPermissions)
        {
            if (requiredPermissions == null || requiredPermissions.Length == 0) return true;
            return requiredPermissions.Any(p => Permissions.Contains(p));
        }
    }

    // Xác định vai trò của kết nối dựa trên API key (so sánh thời gian hằng để tránh timing attack)
    public class ApiKeyValidator
    {
        private readonly byte[] _adminKey;
        private readonly byte[] _agentKey;

        public ApiKeyValidator(ApiKeyOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.AdminApiKey) || string.IsNullOrWhiteSpace(options.AgentApiKey))
            {
                throw new InvalidOperationException(
                    "Thiếu cấu hình Auth:AdminApiKey / Auth:AgentApiKey. " +
                    "Hãy khai báo trong appsettings.local.json, user-secrets hoặc biến môi trường (Auth__AdminApiKey, Auth__AgentApiKey).");
            }

            if (options.AdminApiKey == options.AgentApiKey)
            {
                throw new InvalidOperationException("Auth:AdminApiKey và Auth:AgentApiKey phải khác nhau.");
            }

            _adminKey = Encoding.UTF8.GetBytes(options.AdminApiKey);
            _agentKey = Encoding.UTF8.GetBytes(options.AgentApiKey);
        }

        public ClientRole Resolve(string? apiKey)
        {
            if (string.IsNullOrEmpty(apiKey)) return ClientRole.None;

            var provided = Encoding.UTF8.GetBytes(apiKey);
            if (CryptographicOperations.FixedTimeEquals(provided, _adminKey)) return ClientRole.Admin;
            if (CryptographicOperations.FixedTimeEquals(provided, _agentKey)) return ClientRole.Agent;
            return ClientRole.None;
        }

        public ClientRole Resolve(HttpContext context)
        {
            var key = context.Request.Headers[HubHeaders.ApiKey].ToString();

            // Fallback query string (?api_key=...) cho các transport không gửi được header
            if (string.IsNullOrEmpty(key))
            {
                key = context.Request.Query["api_key"].ToString();
            }

            return Resolve(key);
        }
    }

    /// <summary>
    /// Marks an endpoint as accessible without authentication (e.g. login or employee self-service portal).
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class AllowPublicPortalAttribute : Attribute
    {
    }

    /// <summary>
    /// Marks an /api endpoint as accessible to both Admin and Agent API keys.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class AllowAgentApiAttribute : Attribute
    {
    }

    /// <summary>
    /// Yêu cầu người dùng phải có ít nhất một trong các mã quyền (permission) được khai báo.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public sealed class RequirePermissionAttribute : Attribute
    {
        public string[] Permissions { get; }

        public RequirePermissionAttribute(params string[] permissions)
        {
            Permissions = permissions ?? Array.Empty<string>();
        }
    }

    public static class HttpContextAuthExtensions
    {
        public static AuthRequestContext GetAuthContext(this HttpContext context)
        {
            if (context.Items.TryGetValue(AuthRequestContext.HttpContextItemKey, out var value)
                && value is AuthRequestContext auth)
            {
                return auth;
            }

            return new AuthRequestContext();
        }

        public static string? ExtractBearerToken(this HttpContext context)
        {
            var authHeader = context.Request.Headers.Authorization.ToString();
            if (!string.IsNullOrWhiteSpace(authHeader)
                && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return authHeader["Bearer ".Length..].Trim();
            }

            // SignalR WebSocket transport gửi JWT qua query string ?access_token=...
            var queryToken = context.Request.Query["access_token"].ToString();
            return string.IsNullOrWhiteSpace(queryToken) ? null : queryToken.Trim();
        }
    }

    public static class ApiKeyMiddlewareExtensions
    {
        // Chặn sớm (401/403) và xác thực kép (JWT Bearer cho Admin + API Key cho Agent/tương thích ngược)
        public static IApplicationBuilder UseApiKeyProtection(this IApplicationBuilder app, string hubPath)
        {
            return app.Use(async (context, next) =>
            {
                var path = context.Request.Path;
                var isApi = path.StartsWithSegments("/api");
                var isHub = path.StartsWithSegments(hubPath);

                if (!isApi && !isHub)
                {
                    await next();
                    return;
                }

                var endpoint = context.GetEndpoint();
                if (endpoint?.Metadata.GetMetadata<AllowPublicPortalAttribute>() != null)
                {
                    await next();
                    return;
                }

                var authContext = ResolveAuthContext(context);
                if (authContext.ClientRole == ClientRole.None)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    if (isApi)
                    {
                        await context.Response.WriteAsJsonAsync(new { message = "Chưa đăng nhập hoặc phiên đăng nhập đã hết hạn." });
                    }
                    return;
                }

                context.Items[AuthRequestContext.HttpContextItemKey] = authContext;

                if (isApi && authContext.ClientRole != ClientRole.Admin)
                {
                    var allowAgent = endpoint?.Metadata.GetMetadata<AllowAgentApiAttribute>() != null;
                    if (!allowAgent || authContext.ClientRole != ClientRole.Agent)
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        await context.Response.WriteAsJsonAsync(new { message = "Không có quyền truy cập tài nguyên này." });
                        return;
                    }
                }

                // Kiểm tra RBAC Permission cho các endpoint Admin có gắn [RequirePermission]
                if (isApi && authContext.ClientRole == ClientRole.Admin && endpoint != null)
                {
                    var requiredAttrs = endpoint.Metadata.GetOrderedMetadata<RequirePermissionAttribute>();
                    foreach (var attr in requiredAttrs)
                    {
                        if (!authContext.HasAnyPermission(attr.Permissions))
                        {
                            context.Response.StatusCode = StatusCodes.Status403Forbidden;
                            await context.Response.WriteAsJsonAsync(new
                            {
                                message = $"Bạn không có quyền thực hiện thao tác này (yêu cầu: {string.Join(" hoặc ", attr.Permissions)})."
                            });
                            return;
                        }
                    }
                }

                await next();
            });
        }

        public static AuthRequestContext ResolveAuthContext(HttpContext context)
        {
            // 1. Ưu tiên JWT Bearer cho Admin / Technician / Auditor
            var bearer = context.ExtractBearerToken();
            if (!string.IsNullOrEmpty(bearer))
            {
                var jwtService = context.RequestServices.GetRequiredService<JwtTokenService>();
                var principal = jwtService.ValidateToken(bearer);
                if (principal != null)
                {
                    return new AuthRequestContext
                    {
                        ClientRole = ClientRole.Admin,
                        UserId = principal.UserId,
                        Username = principal.Username,
                        OperatorName = principal.DisplayName,
                        Roles = principal.Roles,
                        Permissions = principal.Permissions
                    };
                }

                // Có gửi Bearer token nhưng không hợp lệ / hết hạn -> từ chối ngay thay vì fallback
                return new AuthRequestContext { ClientRole = ClientRole.None };
            }

            // 2. Fallback X-Api-Key (Agent máy trạm hoặc AdminApiKey tương thích ngược)
            var validator = context.RequestServices.GetRequiredService<ApiKeyValidator>();
            var role = validator.Resolve(context);
            if (role == ClientRole.Admin)
            {
                var operatorHeader = context.Request.Headers[HubHeaders.OperatorName].ToString();
                return new AuthRequestContext
                {
                    ClientRole = ClientRole.Admin,
                    OperatorName = string.IsNullOrWhiteSpace(operatorHeader) ? "IT Admin" : operatorHeader.Trim(),
                    Roles = new[] { Permissions.SystemRoles.SuperAdmin },
                    Permissions = Permissions.ValidCodes
                };
            }

            if (role == ClientRole.Agent)
            {
                return new AuthRequestContext { ClientRole = ClientRole.Agent };
            }

            return new AuthRequestContext { ClientRole = ClientRole.None };
        }
    }
}
