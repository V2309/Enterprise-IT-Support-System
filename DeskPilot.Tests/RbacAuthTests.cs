using System;
using System.Collections.Generic;
using DeskPilot.Server.Security;
using DeskPilot.Shared.Security;
using Xunit;

namespace DeskPilot.Tests;

public class RbacAuthTests
{
    [Fact]
    public void PasswordHasher_HashAndVerify_WorksAndUsesUniqueSalts()
    {
        var hash1 = PasswordHasher.Hash("StrongP@ss123");
        var hash2 = PasswordHasher.Hash("StrongP@ss123");

        Assert.NotEqual(hash1, hash2);
        Assert.True(PasswordHasher.Verify("StrongP@ss123", hash1));
        Assert.True(PasswordHasher.Verify("StrongP@ss123", hash2));
        Assert.False(PasswordHasher.Verify("WrongP@ss123", hash1));
        Assert.False(PasswordHasher.Verify("", hash1));
        Assert.False(PasswordHasher.Verify("StrongP@ss123", "invalid.hash"));
    }

    [Fact]
    public void JwtTokenService_CreateAndValidate_RoundTripsClaims()
    {
        var jwt = new JwtTokenService(new JwtOptions
        {
            SigningKey = "super-secret-test-signing-key-at-least-32-chars!!",
            Issuer = "DeskPilot.Test",
            Audience = "DeskPilot.Admin.Test",
            AccessTokenMinutes = 60
        });

        var userId = Guid.NewGuid();
        var (token, expires) = jwt.CreateToken(
            userId,
            "tech01",
            "Nguyễn Văn A",
            new[] { Permissions.SystemRoles.Technician, "CustomRole" },
            new[] { Permissions.DashboardView, Permissions.RemoteExecute });

        Assert.True(expires > DateTime.UtcNow.AddMinutes(50));

        var principal = jwt.ValidateToken(token);
        Assert.NotNull(principal);
        Assert.Equal(userId, principal!.UserId);
        Assert.Equal("tech01", principal.Username);
        Assert.Equal("Nguyễn Văn A", principal.FullName);
        Assert.Contains(Permissions.SystemRoles.Technician, principal.Roles);
        Assert.Contains("CustomRole", principal.Roles);
        Assert.Contains(Permissions.DashboardView, principal.Permissions);
        Assert.Contains(Permissions.RemoteExecute, principal.Permissions);
        Assert.DoesNotContain(Permissions.UsersManage, principal.Permissions);
    }

    [Fact]
    public void JwtTokenService_RejectsTamperedOrWrongKeyTokens()
    {
        var jwt1 = new JwtTokenService(new JwtOptions { SigningKey = "key-one-012345678901234567890123456789" });
        var jwt2 = new JwtTokenService(new JwtOptions { SigningKey = "key-two-987654321098765432109876543210" });

        var (token, _) = jwt1.CreateToken(Guid.NewGuid(), "admin", "Admin", new[] { "SuperAdmin" }, Permissions.SuperAdminDefaults);

        // Sai key phải bị từ chối
        Assert.Null(jwt2.ValidateToken(token));

        // Sửa chữ ký phải bị từ chối
        var tampered = token[..^2] + (token[^1] == 'a' ? "bb" : "aa");
        Assert.Null(jwt1.ValidateToken(tampered));

        // Token rỗng / sai định dạng
        Assert.Null(jwt1.ValidateToken(null));
        Assert.Null(jwt1.ValidateToken("not.a.valid.jwt.token"));
    }

    [Fact]
    public void Permissions_Sanitize_FiltersInvalidAndDuplicates()
    {
        var cleaned = Permissions.Sanitize(new[]
        {
            Permissions.DashboardView,
            "DASHBOARD.VIEW",
            "fake.permission",
            "  ",
            Permissions.RemoteExecute
        });

        Assert.Equal(2, cleaned.Count);
        Assert.Contains(Permissions.DashboardView, cleaned, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(Permissions.RemoteExecute, cleaned, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void AuthRequestContext_HasAnyPermission_EnforcesRbac()
    {
        var viewer = new AuthRequestContext
        {
            ClientRole = ClientRole.Admin,
            UserId = Guid.NewGuid(),
            Username = "viewer01",
            OperatorName = "Xem báo cáo",
            Roles = new[] { "Viewer" },
            Permissions = new HashSet<string>(
                new[] { Permissions.DashboardView, Permissions.TicketsView, Permissions.AssetsView },
                StringComparer.OrdinalIgnoreCase)
        };

        Assert.True(viewer.HasAnyPermission(Permissions.DashboardView));
        Assert.True(viewer.HasAnyPermission(Permissions.AssetsManage, Permissions.AssetsView));
        Assert.False(viewer.HasAnyPermission(Permissions.RemoteExecute));
        Assert.False(viewer.HasAnyPermission(Permissions.UsersManage, Permissions.RolesManage));
    }
}
