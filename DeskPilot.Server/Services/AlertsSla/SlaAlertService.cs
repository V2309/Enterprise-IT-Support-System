using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services.Notifications;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services.AlertsSla
{
    public class SlaAlertService : ISlaAlertService
    {
        public static readonly HashSet<string> SafeAutoRemediateCommands = new(StringComparer.OrdinalIgnoreCase)
        {
            RemoteCommands.ClearTempFiles,
            RemoteCommands.RestartSpooler,
            RemoteCommands.FlushDns
        };

        private readonly AppDbContext _db;
        private readonly ILogger<SlaAlertService> _logger;

        public SlaAlertService(AppDbContext db, ILogger<SlaAlertService> logger)
        {
            _db = db;
            _logger = logger;
        }

        public async Task EnsureSeedDefaultsAsync(CancellationToken ct = default)
        {
            bool changed = false;

            // 1. Seed 4 chính sách SLA mặc định theo Priority (24/7)
            var existingPolicies = await _db.SlaPolicies.ToListAsync(ct);
            var defaultPolicies = new[]
            {
                new SlaPolicy { Priority = TicketPriority.Critical, TargetMinutes = 30, WarningBeforeMinutes = 15, AutoEscalate = true, UpdatedAt = DateTime.UtcNow },
                new SlaPolicy { Priority = TicketPriority.High, TargetMinutes = 120, WarningBeforeMinutes = 20, AutoEscalate = true, UpdatedAt = DateTime.UtcNow },
                new SlaPolicy { Priority = TicketPriority.Medium, TargetMinutes = 480, WarningBeforeMinutes = 30, AutoEscalate = true, UpdatedAt = DateTime.UtcNow },
                new SlaPolicy { Priority = TicketPriority.Low, TargetMinutes = 1440, WarningBeforeMinutes = 30, AutoEscalate = true, UpdatedAt = DateTime.UtcNow }
            };

            foreach (var def in defaultPolicies)
            {
                if (!existingPolicies.Any(p => p.Priority == def.Priority))
                {
                    _db.SlaPolicies.Add(def);
                    changed = true;
                }
            }

            // 2. Seed 3 Alert Rules mặc định nếu bảng đang trống
            if (!await _db.AlertRules.AnyAsync(ct))
            {
                _db.AlertRules.AddRange(
                    new AlertRule
                    {
                        Id = Guid.NewGuid(),
                        Name = "Ổ đĩa đầy kéo dài (> 92% / 5 phút)",
                        Description = "Tự động chạy dọn file tạm (%TEMP%) khi ổ C vượt 92% liên tục trong 5 phút; nếu vẫn đầy sẽ tạo Ticket.",
                        MetricType = AlertMetricType.DiskPercent,
                        ThresholdValue = 92,
                        DurationSeconds = 300,
                        CooldownMinutes = 30,
                        Priority = TicketPriority.High,
                        Category = TicketCategory.Hardware,
                        AutoRemediateCommand = RemoteCommands.ClearTempFiles,
                        CreateTicketOnTrigger = false,
                        SendEmailOnTrigger = true,
                        CriticalMachinesOnly = false,
                        IsEnabled = true,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    },
                    new AlertRule
                    {
                        Id = Guid.NewGuid(),
                        Name = "CPU quá tải liên tục (> 95% / 3 phút)",
                        Description = "Tự động tạo Ticket mức Cao và gửi cảnh báo Email khi CPU vượt 95% liên tục trong 3 phút.",
                        MetricType = AlertMetricType.CpuPercent,
                        ThresholdValue = 95,
                        DurationSeconds = 180,
                        CooldownMinutes = 30,
                        Priority = TicketPriority.High,
                        Category = TicketCategory.Hardware,
                        AutoRemediateCommand = null,
                        CreateTicketOnTrigger = true,
                        SendEmailOnTrigger = true,
                        CriticalMachinesOnly = false,
                        IsEnabled = true,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    },
                    new AlertRule
                    {
                        Id = Guid.NewGuid(),
                        Name = "Print Spooler dừng (> 60 giây)",
                        Description = "Tự động khởi động lại dịch vụ Print Spooler khi dừng liên tục quá 60 giây trước khi nhân viên kịp báo lỗi.",
                        MetricType = AlertMetricType.SpoolerStopped,
                        ThresholdValue = 1,
                        DurationSeconds = 60,
                        CooldownMinutes = 15,
                        Priority = TicketPriority.Medium,
                        Category = TicketCategory.Printer,
                        AutoRemediateCommand = RemoteCommands.RestartSpooler,
                        CreateTicketOnTrigger = false,
                        SendEmailOnTrigger = true,
                        CriticalMachinesOnly = false,
                        IsEnabled = true,
                        CreatedAt = DateTime.UtcNow,
                        UpdatedAt = DateTime.UtcNow
                    });
                changed = true;
            }

            // 3. Seed bản ghi kênh Email SMTP mặc định nếu chưa có
            if (!await _db.NotificationChannels.AnyAsync(c => c.ChannelType == SmtpEmailNotificationSender.TypeName, ct))
            {
                _db.NotificationChannels.Add(new NotificationChannel
                {
                    Id = Guid.NewGuid(),
                    ChannelType = SmtpEmailNotificationSender.TypeName,
                    Name = "Email SMTP",
                    IsEnabled = false,
                    ConfigJson = JsonSerializer.Serialize(new StoredEmailChannelConfig()),
                    SubscribedEventsJson = JsonSerializer.Serialize(NotificationEventTypes.All),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                });
                changed = true;
            }

            if (changed)
            {
                await _db.SaveChangesAsync(ct);
                _logger.LogInformation("[AlertsSla] Đã khởi tạo dữ liệu mặc định cho SLA Policies, Alert Rules và Notification Channels.");
            }
        }

        public async Task<List<SlaPolicyDto>> GetSlaPoliciesAsync(CancellationToken ct = default)
        {
            var policies = await _db.SlaPolicies.AsNoTracking().ToListAsync(ct);
            return policies
                .OrderByDescending(p => p.Priority)
                .Select(ToSlaDto)
                .ToList();
        }

        public async Task<Dictionary<TicketPriority, SlaPolicy>> GetSlaPolicyMapAsync(CancellationToken ct = default)
        {
            var list = await _db.SlaPolicies.AsNoTracking().ToListAsync(ct);
            var map = list.ToDictionary(p => p.Priority);

            // Fallback an toàn nếu chưa seed
            map.TryAdd(TicketPriority.Critical, new SlaPolicy { Priority = TicketPriority.Critical, TargetMinutes = 30, WarningBeforeMinutes = 15, AutoEscalate = true });
            map.TryAdd(TicketPriority.High, new SlaPolicy { Priority = TicketPriority.High, TargetMinutes = 120, WarningBeforeMinutes = 20, AutoEscalate = true });
            map.TryAdd(TicketPriority.Medium, new SlaPolicy { Priority = TicketPriority.Medium, TargetMinutes = 480, WarningBeforeMinutes = 30, AutoEscalate = true });
            map.TryAdd(TicketPriority.Low, new SlaPolicy { Priority = TicketPriority.Low, TargetMinutes = 1440, WarningBeforeMinutes = 30, AutoEscalate = true });
            return map;
        }

        public async Task<List<SlaPolicyDto>> UpdateSlaPoliciesAsync(List<SlaPolicyDto> policies, CancellationToken ct = default)
        {
            var existing = await _db.SlaPolicies.ToListAsync(ct);
            foreach (var dto in policies)
            {
                if (!Enum.TryParse<TicketPriority>(dto.Priority, true, out var priority))
                    continue;

                var target = Math.Clamp(dto.TargetMinutes, 5, 43200);
                var warning = Math.Clamp(dto.WarningBeforeMinutes, 1, Math.Max(1, target - 1));

                var entity = existing.FirstOrDefault(p => p.Priority == priority);
                if (entity == null)
                {
                    entity = new SlaPolicy { Priority = priority };
                    _db.SlaPolicies.Add(entity);
                    existing.Add(entity);
                }

                entity.TargetMinutes = target;
                entity.WarningBeforeMinutes = warning;
                entity.AutoEscalate = dto.AutoEscalate;
                entity.UpdatedAt = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync(ct);
            return await GetSlaPoliciesAsync(ct);
        }

        public async Task<List<AlertRuleDto>> GetAlertRulesAsync(CancellationToken ct = default)
        {
            var rules = await _db.AlertRules.AsNoTracking()
                .OrderByDescending(r => r.IsEnabled)
                .ThenBy(r => r.Name)
                .ToListAsync(ct);
            return rules.Select(ToRuleDto).ToList();
        }

        public async Task<List<AlertRule>> GetEnabledAlertRuleEntitiesAsync(CancellationToken ct = default)
        {
            return await _db.AlertRules.AsNoTracking()
                .Where(r => r.IsEnabled)
                .ToListAsync(ct);
        }

        public async Task<AlertRuleDto> CreateAlertRuleAsync(AlertRuleUpsertRequest request, CancellationToken ct = default)
        {
            var entity = new AlertRule
            {
                Id = Guid.NewGuid(),
                CreatedAt = DateTime.UtcNow
            };
            ApplyRuleRequest(entity, request);
            _db.AlertRules.Add(entity);
            await _db.SaveChangesAsync(ct);
            return ToRuleDto(entity);
        }

        public async Task<AlertRuleDto?> UpdateAlertRuleAsync(Guid id, AlertRuleUpsertRequest request, CancellationToken ct = default)
        {
            var entity = await _db.AlertRules.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (entity == null) return null;

            ApplyRuleRequest(entity, request);
            await _db.SaveChangesAsync(ct);
            return ToRuleDto(entity);
        }

        public async Task<bool> DeleteAlertRuleAsync(Guid id, CancellationToken ct = default)
        {
            var entity = await _db.AlertRules.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (entity == null) return false;

            _db.AlertRules.Remove(entity);
            await _db.SaveChangesAsync(ct);
            return true;
        }

        public async Task<List<AlertEventDto>> GetRecentAlertEventsAsync(int limit = 100, CancellationToken ct = default)
        {
            limit = Math.Clamp(limit, 1, 500);
            var list = await _db.AlertEvents.AsNoTracking()
                .OrderByDescending(e => e.CreatedAt)
                .Take(limit)
                .ToListAsync(ct);
            return list.Select(ToEventDto).ToList();
        }

        public async Task<AlertEventDto> RecordAlertEventAsync(AlertEvent entity, CancellationToken ct = default)
        {
            entity.CreatedAt = DateTime.UtcNow;
            if (entity.Title.Length > 250) entity.Title = entity.Title[..250];
            if (entity.Message.Length > 2000) entity.Message = entity.Message[..2000];
            if (entity.ActionTaken?.Length > 250) entity.ActionTaken = entity.ActionTaken[..250];
            if (entity.EmailError?.Length > 500) entity.EmailError = entity.EmailError[..500];

            _db.AlertEvents.Add(entity);
            await _db.SaveChangesAsync(ct);
            return ToEventDto(entity);
        }

        private static void ApplyRuleRequest(AlertRule entity, AlertRuleUpsertRequest request)
        {
            entity.Name = string.IsNullOrWhiteSpace(request.Name) ? "Quy tắc cảnh báo mới" : request.Name.Trim();
            entity.Description = (request.Description ?? string.Empty).Trim();
            entity.MetricType = Enum.TryParse<AlertMetricType>(request.MetricType, true, out var mt)
                ? mt : AlertMetricType.CpuPercent;
            entity.ThresholdValue = Math.Clamp(request.ThresholdValue, 1, 100);
            entity.DurationSeconds = Math.Clamp(request.DurationSeconds, 10, 86400);
            entity.CooldownMinutes = Math.Clamp(request.CooldownMinutes, 1, 1440);
            entity.Priority = Enum.TryParse<TicketPriority>(request.Priority, true, out var p)
                ? p : TicketPriority.High;
            entity.Category = Enum.TryParse<TicketCategory>(request.Category, true, out var c)
                ? c : TicketCategory.Hardware;

            // Whitelist lệnh Auto-Remediation an toàn
            var normalizedCmd = RemoteCommands.Normalize(request.AutoRemediateCommand);
            entity.AutoRemediateCommand = normalizedCmd != null && SafeAutoRemediateCommands.Contains(normalizedCmd)
                ? normalizedCmd
                : null;

            entity.CreateTicketOnTrigger = request.CreateTicketOnTrigger;
            entity.SendEmailOnTrigger = request.SendEmailOnTrigger;
            entity.CriticalMachinesOnly = request.CriticalMachinesOnly;
            entity.IsEnabled = request.IsEnabled;
            entity.UpdatedAt = DateTime.UtcNow;
        }

        private static SlaPolicyDto ToSlaDto(SlaPolicy p) => new()
        {
            Id = p.Id,
            Priority = p.Priority.ToString(),
            TargetMinutes = p.TargetMinutes,
            WarningBeforeMinutes = p.WarningBeforeMinutes,
            AutoEscalate = p.AutoEscalate,
            UpdatedAtUtc = p.UpdatedAt
        };

        private static AlertRuleDto ToRuleDto(AlertRule r) => new()
        {
            Id = r.Id,
            Name = r.Name,
            Description = r.Description,
            MetricType = r.MetricType.ToString(),
            ThresholdValue = r.ThresholdValue,
            DurationSeconds = r.DurationSeconds,
            CooldownMinutes = r.CooldownMinutes,
            Priority = r.Priority.ToString(),
            Category = r.Category.ToString(),
            AutoRemediateCommand = r.AutoRemediateCommand,
            CreateTicketOnTrigger = r.CreateTicketOnTrigger,
            SendEmailOnTrigger = r.SendEmailOnTrigger,
            CriticalMachinesOnly = r.CriticalMachinesOnly,
            IsEnabled = r.IsEnabled,
            CreatedAtUtc = r.CreatedAt,
            UpdatedAtUtc = r.UpdatedAt
        };

        internal static AlertEventDto ToEventDto(AlertEvent e) => new()
        {
            Id = e.Id,
            RuleId = e.RuleId,
            RuleName = e.RuleName,
            EventType = e.EventType,
            Severity = e.Severity,
            MachineName = e.MachineName,
            Title = e.Title,
            Message = e.Message,
            ActionTaken = e.ActionTaken,
            RelatedTicketId = e.RelatedTicketId,
            EmailSent = e.EmailSent,
            EmailError = e.EmailError,
            CreatedAt = e.CreatedAt
        };
    }
}
