using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Hubs;
using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services;
using DeskPilot.Server.Services.AlertsSla;
using DeskPilot.Server.Services.Background;
using DeskPilot.Server.Services.Notifications;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DeskPilot.Tests;

public class SlaAndAlertsTests
{
    private static AppDbContext CreateInMemoryDb(string? dbName = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(dbName ?? $"sla_alerts_{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options);
    }

    [Theory]
    [InlineData("Kẹt máy in tầng 3 không in được", TicketCategory.Printer, TicketPriority.High)]
    [InlineData("Máy mất mạng Wifi không kết nối VPN", TicketCategory.Network, TicketPriority.High)]
    [InlineData("Màn hình xanh BSOD khẩn cấp trên server kế toán", TicketCategory.Hardware, TicketPriority.Critical)]
    [InlineData("Nhắc bảo trì định kỳ máy tính", TicketCategory.Hardware, TicketPriority.Low)]
    [InlineData("Không mở được file Excel và Outlook", TicketCategory.Software, TicketPriority.Medium)]
    public async Task TicketTriageService_ClassifiesCommonVietnameseIssuesByRule(
        string description,
        TicketCategory expectedCategory,
        TicketPriority expectedPriority)
    {
        var triage = new TicketTriageService(NullLogger<TicketTriageService>.Instance);

        var result = await triage.TriageAsync(description, "PC-TEST-01");

        Assert.Equal(expectedCategory, result.Category);
        Assert.Equal(expectedPriority, result.Priority);
        Assert.Equal("Rule", result.Source);
    }

    [Fact]
    public void TicketTriageService_ParsesAiJsonSafely()
    {
        var parsed = TicketTriageService.ParseAiJson("```json\n{\"priority\":\"Critical\",\"category\":\"Network\"}\n```");
        Assert.NotNull(parsed);
        Assert.Equal(TicketPriority.Critical, parsed!.Priority);
        Assert.Equal(TicketCategory.Network, parsed.Category);
        Assert.Equal("AI", parsed.Source);
    }

    [Fact]
    public async Task TicketService_AutoAssignsToLeastLoadedSpecialist_AndSetsSlaDueAt()
    {
        await using var db = CreateInMemoryDb();
        var slaService = new SlaAlertService(db, NullLogger<SlaAlertService>.Instance);
        await slaService.EnsureSeedDefaultsAsync();

        var techRole = new Role
        {
            Id = Guid.NewGuid(),
            Name = Permissions.SystemRoles.Technician,
            PermissionsJson = JsonSerializer.Serialize(Permissions.TechnicianDefaults),
            IsSystem = true
        };
        db.Roles.Add(techRole);

        var netTech1 = new User { Id = Guid.NewGuid(), Username = "net1", FullName = "KTV Mạng 1", SpecialtiesJson = "[\"Network\"]", IsActive = true };
        var netTech2 = new User { Id = Guid.NewGuid(), Username = "net2", FullName = "KTV Mạng 2", SpecialtiesJson = "[\"Network\"]", IsActive = true };
        var printTech = new User { Id = Guid.NewGuid(), Username = "print1", FullName = "KTV Máy in", SpecialtiesJson = "[\"Printer\"]", IsActive = true };
        db.Users.AddRange(netTech1, netTech2, printTech);
        db.UserRoles.AddRange(
            new UserRole { UserId = netTech1.Id, RoleId = techRole.Id },
            new UserRole { UserId = netTech2.Id, RoleId = techRole.Id },
            new UserRole { UserId = printTech.Id, RoleId = techRole.Id });

        // Tạo sẵn 1 ticket mở cho net1 để net2 có tải thấp hơn
        db.Tickets.Add(new Ticket
        {
            MachineName = "PC-OLD",
            UserName = "old",
            Description = "Old network ticket",
            Status = TicketStatus.Open,
            AssignedToUserId = netTech1.Id,
            AssignedToName = netTech1.FullName
        });
        await db.SaveChangesAsync();

        var triage = new TicketTriageService(NullLogger<TicketTriageService>.Instance);
        var ticketService = new TicketService(db, NullLogger<TicketService>.Instance, triage, slaService);

        var createdNet = await ticketService.CreateAsync("PC-KT-01", "userA", "Mất mạng LAN không vào được Internet");
        Assert.Equal("Network", createdNet.Category);
        Assert.Equal("High", createdNet.Priority);
        Assert.Equal(netTech2.Id, createdNet.AssignedToUserId); // ít tải hơn net1
        Assert.NotNull(createdNet.SlaDueAt);
        Assert.Null(createdNet.FirstResponseAt); // Auto-assign chưa tính là người thật phản hồi

        // Khi IT phản hồi (chat hoặc lệnh) -> tự ghi nhận FirstResponseAt
        var updated = await ticketService.RecordFirstResponseByMachineAsync("PC-KT-01");
        Assert.Single(updated);
        Assert.NotNull(updated[0].FirstResponseAt);
        Assert.Equal("InProgress", updated[0].Status);

        // Ticket máy in -> gán cho printTech
        var createdPrint = await ticketService.CreateAsync("PC-NS-02", "userB", "Kẹt giấy máy in phòng nhân sự");
        Assert.Equal("Printer", createdPrint.Category);
        Assert.Equal(printTech.Id, createdPrint.AssignedToUserId);
    }

    [Fact]
    public async Task SlaAlertService_SeedsDefaults_AndEnforcesAutoRemediationWhitelist()
    {
        await using var db = CreateInMemoryDb();
        var slaService = new SlaAlertService(db, NullLogger<SlaAlertService>.Instance);
        await slaService.EnsureSeedDefaultsAsync();

        var policies = await slaService.GetSlaPoliciesAsync();
        var rules = await slaService.GetAlertRulesAsync();

        Assert.Equal(4, policies.Count);
        Assert.Equal(3, rules.Count);

        // Thử tạo rule với lệnh không nằm trong whitelist (KillProcess) -> phải bị chặn (null)
        var createdUnsafe = await slaService.CreateAlertRuleAsync(new AlertRuleUpsertRequest
        {
            Name = "Unsafe test",
            MetricType = "CpuPercent",
            ThresholdValue = 95,
            DurationSeconds = 60,
            CooldownMinutes = 10,
            AutoRemediateCommand = "KillProcess:1234:chrome"
        });
        Assert.Null(createdUnsafe.AutoRemediateCommand);

        // Lệnh an toàn ClearTempFiles -> được chấp nhận
        var createdSafe = await slaService.CreateAlertRuleAsync(new AlertRuleUpsertRequest
        {
            Name = "Safe test",
            MetricType = "DiskPercent",
            ThresholdValue = 90,
            DurationSeconds = 120,
            CooldownMinutes = 15,
            AutoRemediateCommand = "ClearTempFiles"
        });
        Assert.Equal(RemoteCommands.ClearTempFiles, createdSafe.AutoRemediateCommand);
    }

    [Fact]
    public void SustainedAlertTracker_EnforcesDuration_Cooldown_Recovery_AndFallback()
    {
        var tracker = new SustainedAlertTracker();
        var rule = new AlertRule
        {
            Id = Guid.NewGuid(),
            Name = "Disk > 92%",
            MetricType = AlertMetricType.DiskPercent,
            ThresholdValue = 92,
            DurationSeconds = 300, // 5 phút
            CooldownMinutes = 30,
            AutoRemediateCommand = RemoteCommands.ClearTempFiles
        };

        var hotMachine = new MachineStatusDto { MachineName = "PC-01", IsOnline = true, DiskUsagePercent = 95 };
        var coolMachine = new MachineStatusDto { MachineName = "PC-01", IsOnline = true, DiskUsagePercent = 70 };
        var t0 = new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Utc);

        // Mới bắt đầu vượt ngưỡng -> chưa trigger
        Assert.Equal(AlertEvaluationOutcome.None, tracker.Evaluate(rule, hotMachine, t0));
        Assert.Equal(AlertEvaluationOutcome.None, tracker.Evaluate(rule, hotMachine, t0.AddSeconds(299)));

        // Đủ 300 giây liên tục -> trigger rule!
        Assert.Equal(AlertEvaluationOutcome.TriggerRule, tracker.Evaluate(rule, hotMachine, t0.AddSeconds(300)));
        tracker.MarkRemediationDispatched(rule.Id, hotMachine.MachineName, t0.AddSeconds(300));

        // Đang trong cooldown -> không trigger lại ngay
        Assert.Equal(AlertEvaluationOutcome.None, tracker.Evaluate(rule, hotMachine, t0.AddSeconds(330)));

        // Sau 150s (nửa duration) mà ổ đĩa vẫn > 92% dù đã ClearTempFiles -> kích hoạt Fallback tạo Ticket!
        Assert.Equal(AlertEvaluationOutcome.TriggerRemediationFallback, tracker.Evaluate(rule, hotMachine, t0.AddSeconds(460)));

        // Fallback chỉ bắn 1 lần cho đợt vi phạm này
        Assert.Equal(AlertEvaluationOutcome.None, tracker.Evaluate(rule, hotMachine, t0.AddSeconds(500)));

        // Máy phục hồi xuống 70% -> reset trạng thái vi phạm
        Assert.Equal(AlertEvaluationOutcome.None, tracker.Evaluate(rule, coolMachine, t0.AddSeconds(600)));

        // Sau cooldown (31 phút sau lần trigger), vượt lại đủ 5 phút -> trigger tiếp
        Assert.Equal(AlertEvaluationOutcome.None, tracker.Evaluate(rule, hotMachine, t0.AddMinutes(36)));
        Assert.Equal(AlertEvaluationOutcome.TriggerRule, tracker.Evaluate(rule, hotMachine, t0.AddMinutes(41)));
    }

    [Fact]
    public async Task SlaMonitorService_WarnsBeforeBreach_AndEscalatesOverdueTicketToSuperAdmin()
    {
        var dbName = $"sla_monitor_{Guid.NewGuid():N}";
        var fakeDispatcher = new FakeNotificationDispatcher();

        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddScoped<ISlaAlertService, SlaAlertService>();
        services.AddSingleton<INotificationDispatcher>(fakeDispatcher);
        services.AddLogging();

        using var provider = services.BuildServiceProvider();

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var slaSvc = scope.ServiceProvider.GetRequiredService<ISlaAlertService>();
            await slaSvc.EnsureSeedDefaultsAsync();

            var superRole = new Role
            {
                Id = Guid.NewGuid(),
                Name = Permissions.SystemRoles.SuperAdmin,
                PermissionsJson = JsonSerializer.Serialize(Permissions.SuperAdminDefaults),
                IsSystem = true
            };
            var lead = new User
            {
                Id = Guid.NewGuid(),
                Username = "lead",
                FullName = "Trưởng nhóm IT",
                Email = "lead@deskpilot.local",
                IsActive = true
            };
            db.Roles.Add(superRole);
            db.Users.Add(lead);
            db.UserRoles.Add(new UserRole { UserId = lead.Id, RoleId = superRole.Id });

            // Ticket 1: sắp quá hạn trong 10 phút (Critical cảnh báo trước 15p)
            db.Tickets.Add(new Ticket
            {
                MachineName = "PC-WARN",
                UserName = "u1",
                Description = "Sắp quá hạn",
                Status = TicketStatus.Open,
                Priority = TicketPriority.Critical,
                CreatedAt = DateTime.UtcNow.AddMinutes(-20),
                SlaDueAt = DateTime.UtcNow.AddMinutes(10)
            });

            // Ticket 2: đã quá hạn 10 phút, chưa có ai nhận -> phải leo thang & gán cho SuperAdmin
            db.Tickets.Add(new Ticket
            {
                MachineName = "PC-OVERDUE",
                UserName = "u2",
                Description = "Đã quá hạn SLA",
                Status = TicketStatus.Open,
                Priority = TicketPriority.High,
                CreatedAt = DateTime.UtcNow.AddHours(-3),
                SlaDueAt = DateTime.UtcNow.AddMinutes(-10)
            });

            await db.SaveChangesAsync();
        }

        var monitor = new SlaMonitorService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new NoOpHubContext(),
            NullLogger<SlaMonitorService>.Instance);

        var summary = await monitor.RunScanOnceAsync();

        Assert.Equal(1, summary.WarningsSent);
        Assert.Equal(1, summary.EscalationsTriggered);
        Assert.Equal(2, fakeDispatcher.SentMessages.Count);

        using (var verifyScope = provider.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var warnTicket = await db.Tickets.FirstAsync(t => t.MachineName == "PC-WARN");
            var overdueTicket = await db.Tickets.FirstAsync(t => t.MachineName == "PC-OVERDUE");
            var events = await db.AlertEvents.ToListAsync();

            Assert.NotNull(warnTicket.SlaWarningSentAt);
            Assert.False(warnTicket.IsEscalated);

            Assert.True(overdueTicket.IsEscalated);
            Assert.Equal("Trưởng nhóm IT", overdueTicket.EscalatedToName);
            Assert.Equal("Trưởng nhóm IT", overdueTicket.AssignedToName);
            Assert.Equal(2, events.Count);
        }

        // Quét lại lần 2 -> không bắn lặp (deduplicated)
        var secondRun = await monitor.RunScanOnceAsync();
        Assert.Equal(0, secondRun.WarningsSent);
        Assert.Equal(0, secondRun.EscalationsTriggered);
    }

    private sealed class FakeNotificationDispatcher : INotificationDispatcher
    {
        public List<OutboundNotificationMessage> SentMessages { get; } = new();

        public Task<NotificationDispatchResult> DispatchAsync(OutboundNotificationMessage message, CancellationToken ct = default)
        {
            SentMessages.Add(message);
            return Task.FromResult(new NotificationDispatchResult(true, null));
        }

        public Task<NotificationDispatchResult> SendDirectEmailAsync(string toEmail, string subject, string bodyText, string severity = "Medium", CancellationToken ct = default)
            => Task.FromResult(new NotificationDispatchResult(true, null));

        public Task<EmailNotificationConfigDto> GetEmailConfigAsync(CancellationToken ct = default)
            => Task.FromResult(new EmailNotificationConfigDto());

        public Task<EmailNotificationConfigDto> SaveEmailConfigAsync(EmailNotificationConfigDto request, CancellationToken ct = default)
            => Task.FromResult(request);

        public Task<TestEmailResultDto> SendTestEmailAsync(string? targetEmail = null, CancellationToken ct = default)
            => Task.FromResult(new TestEmailResultDto { Success = true, Message = "OK" });

        public Task<bool> ShouldNotifyBorrowerOnLoanDueAsync(CancellationToken ct = default)
            => Task.FromResult(true);
    }

    private sealed class NoOpHubContext : IHubContext<SupportHub>
    {
        public IHubClients Clients { get; } = new NoOpHubClients();
        public IGroupManager Groups { get; } = new NoOpGroupManager();
    }

    private sealed class NoOpHubClients : IHubClients
    {
        private static readonly IClientProxy Proxy = new NoOpClientProxy();
        public IClientProxy All => Proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Proxy;
        public IClientProxy Client(string connectionId) => Proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Proxy;
        public IClientProxy Group(string groupName) => Proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => Proxy;
        public IClientProxy User(string userId) => Proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => Proxy;
    }

    private sealed class NoOpClientProxy : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class NoOpGroupManager : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
