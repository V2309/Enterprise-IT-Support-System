using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DeskPilot.Server.Security
{
    public class JwtOptions
    {
        public const string SectionName = "Jwt";

        /// <summary>Khóa bí mật ký HS256 (khuyến nghị >= 32 ký tự). Nếu bỏ trống sẽ dẫn xuất từ Auth:AdminApiKey.</summary>
        public string SigningKey { get; set; } = string.Empty;
        public string Issuer { get; set; } = "DeskPilot.Server";
        public string Audience { get; set; } = "DeskPilot.Admin";
        public int AccessTokenMinutes { get; set; } = 480;
    }

    public sealed class JwtPrincipal
    {
        public Guid UserId { get; init; }
        public string Username { get; init; } = string.Empty;
        public string FullName { get; init; } = string.Empty;
        public IReadOnlyList<string> Roles { get; init; } = Array.Empty<string>();
        public IReadOnlySet<string> Permissions { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public DateTime ExpiresAtUtc { get; init; }

        public string DisplayName => string.IsNullOrWhiteSpace(FullName) ? Username : FullName;
    }

    /// <summary>
    /// Tạo và xác thực JWT chuẩn RFC 7519 (HS256) không phụ thuộc thư viện ngoài.
    /// </summary>
    public sealed class JwtTokenService
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly byte[] _signingKey;
        private readonly string _issuer;
        private readonly string _audience;
        private readonly int _accessTokenMinutes;

        public JwtTokenService(JwtOptions options, ApiKeyOptions? fallbackApiKeys = null)
        {
            var rawKey = options.SigningKey;
            if (string.IsNullOrWhiteSpace(rawKey))
            {
                var seed = !string.IsNullOrWhiteSpace(fallbackApiKeys?.AdminApiKey)
                    ? $"deskpilot-jwt::{fallbackApiKeys.AdminApiKey}"
                    : "deskpilot-jwt::dev-fallback-signing-key-change-me";
                _signingKey = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
            }
            else
            {
                var bytes = Encoding.UTF8.GetBytes(rawKey);
                _signingKey = bytes.Length >= 32 ? bytes : SHA256.HashData(bytes);
            }

            _issuer = string.IsNullOrWhiteSpace(options.Issuer) ? "DeskPilot.Server" : options.Issuer.Trim();
            _audience = string.IsNullOrWhiteSpace(options.Audience) ? "DeskPilot.Admin" : options.Audience.Trim();
            _accessTokenMinutes = options.AccessTokenMinutes is > 0 and <= 43200 ? options.AccessTokenMinutes : 480;
        }

        public (string Token, DateTime ExpiresAtUtc) CreateToken(
            Guid userId,
            string username,
            string fullName,
            IEnumerable<string> roles,
            IEnumerable<string> permissions)
        {
            var now = DateTime.UtcNow;
            var expires = now.AddMinutes(_accessTokenMinutes);

            var headerJson = JsonSerializer.Serialize(new { alg = "HS256", typ = "JWT" }, JsonOpts);
            var payload = new JwtPayloadModel
            {
                Sub = userId.ToString(),
                Username = username,
                FullName = fullName,
                Roles = roles.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Permissions = permissions.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Iss = _issuer,
                Aud = _audience,
                Iat = new DateTimeOffset(now).ToUnixTimeSeconds(),
                Exp = new DateTimeOffset(expires).ToUnixTimeSeconds()
            };
            var payloadJson = JsonSerializer.Serialize(payload, JsonOpts);

            var encodedHeader = Base64UrlEncode(Encoding.UTF8.GetBytes(headerJson));
            var encodedPayload = Base64UrlEncode(Encoding.UTF8.GetBytes(payloadJson));
            var signingInput = $"{encodedHeader}.{encodedPayload}";

            var signature = ComputeHmacSha256(signingInput);
            var encodedSignature = Base64UrlEncode(signature);

            return ($"{signingInput}.{encodedSignature}", expires);
        }

        public JwtPrincipal? ValidateToken(string? token)
        {
            if (string.IsNullOrWhiteSpace(token)) return null;

            var parts = token.Trim().Split('.');
            if (parts.Length != 3) return null;

            try
            {
                var headerBytes = Base64UrlDecode(parts[0]);
                using var headerDoc = JsonDocument.Parse(headerBytes);
                if (!headerDoc.RootElement.TryGetProperty("alg", out var algProp)
                    || !string.Equals(algProp.GetString(), "HS256", StringComparison.Ordinal))
                {
                    return null;
                }

                var signingInput = $"{parts[0]}.{parts[1]}";
                var expectedSig = ComputeHmacSha256(signingInput);
                var providedSig = Base64UrlDecode(parts[2]);

                if (!CryptographicOperations.FixedTimeEquals(providedSig, expectedSig))
                    return null;

                var payloadBytes = Base64UrlDecode(parts[1]);
                var payload = JsonSerializer.Deserialize<JwtPayloadModel>(payloadBytes, JsonOpts);
                if (payload == null) return null;

                if (!string.Equals(payload.Iss, _issuer, StringComparison.Ordinal)
                    || !string.Equals(payload.Aud, _audience, StringComparison.Ordinal))
                {
                    return null;
                }

                var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                if (payload.Exp <= nowUnix) return null;

                if (!Guid.TryParse(payload.Sub, out var userId)) return null;

                return new JwtPrincipal
                {
                    UserId = userId,
                    Username = payload.Username ?? string.Empty,
                    FullName = payload.FullName ?? string.Empty,
                    Roles = payload.Roles ?? new List<string>(),
                    Permissions = new HashSet<string>(payload.Permissions ?? new List<string>(), StringComparer.OrdinalIgnoreCase),
                    ExpiresAtUtc = DateTimeOffset.FromUnixTimeSeconds(payload.Exp).UtcDateTime
                };
            }
            catch
            {
                return null;
            }
        }

        private byte[] ComputeHmacSha256(string input)
        {
            using var hmac = new HMACSHA256(_signingKey);
            return hmac.ComputeHash(Encoding.UTF8.GetBytes(input));
        }

        private static string Base64UrlEncode(byte[] bytes)
            => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] Base64UrlDecode(string input)
        {
            var s = input.Replace('-', '+').Replace('_', '/');
            switch (s.Length % 4)
            {
                case 2: s += "=="; break;
                case 3: s += "="; break;
                case 0: break;
                default: throw new FormatException("Invalid Base64Url length.");
            }
            return Convert.FromBase64String(s);
        }

        private sealed class JwtPayloadModel
        {
            public string Sub { get; set; } = string.Empty;
            public string Username { get; set; } = string.Empty;
            public string FullName { get; set; } = string.Empty;
            public List<string> Roles { get; set; } = new();
            public List<string> Permissions { get; set; } = new();
            public string Iss { get; set; } = string.Empty;
            public string Aud { get; set; } = string.Empty;
            public long Iat { get; set; }
            public long Exp { get; set; }
        }
    }
}
