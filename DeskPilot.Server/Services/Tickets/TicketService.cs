using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services.AlertsSla;
using DeskPilot.Server.Services.Auth;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.EntityFrameworkCore;

namespace DeskPilot.Server.Services
{
    public class TicketService : ITicketService
    {
        private readonly AppDbContext _db;
        private readonly ILogger<TicketService> _logger;
        private readonly ITicketTriageService? _triageService;
        private readonly ISlaAlertService? _slaAlertService;

        public TicketService(
            AppDbContext db,
            ILogger<TicketService> logger,
            ITicketTriageService? triageService = null,
            ISlaAlertService? slaAlertService = null)
        {
            _db = db;
            _logger = logger;
            _triageService = triageService;
            _slaAlertService = slaAlertService;
        }

        public Task<TicketDto> CreateAsync(string machineName, string userName, string description, CancellationToken ct = default) =>
            CreateAsync(machineName, userName, description, null, null, null, autoAssign: true, ct);

        public async Task<TicketDto> CreateAsync(
            string machineName,
            string userName,
            string description,
            TicketPriority? priorityOverride,
            TicketCategory? categoryOverride,
            string? triageSourceOverride = null,
            bool autoAssign = true,
            CancellationToken ct = default)
        {
            var now = DateTime.UtcNow;
            var safeMachine = string.IsNullOrWhiteSpace(machineName) ? "Unknown" : machineName.Trim();
            var safeUser = string.IsNullOrWhiteSpace(userName) ? "Unknown" : userName.Trim();
            var safeDesc = description ?? string.Empty;

            // 1. Auto-Triage Hybrid (Rule trước, AI fallback nếu mô tả mơ hồ)
            TicketPriority priority;
            TicketCategory category;
            string triageSource;

            if (priorityOverride.HasValue && categoryOverride.HasValue)
            {
                priority = priorityOverride.Value;
                category = categoryOverride.Value;
                triageSource = triageSourceOverride ?? "System";
            }
            else if (_triageService != null)
            {
                var triaged = await _triageService.TriageAsync(safeDesc, safeMachine, ct);
                priority = priorityOverride ?? triaged.Priority;
                category = categoryOverride ?? triaged.Category;
                triageSource = triageSourceOverride ?? triaged.Source;
            }
            else
            {
                var normalized = TicketTriageService.RemoveDiacritics(safeDesc.ToLowerInvariant());
                var (ruleCat, _) = TicketTriageService.MatchCategoryByRule(normalized);
                var (rulePri, _) = TicketTriageService.MatchPriorityByRule(normalized);
                priority = priorityOverride ?? rulePri;
                category = categoryOverride ?? ruleCat;
                triageSource = triageSourceOverride ?? "Rule";
            }

            // 2. Tính hạn SLA từ bảng chính sách sla_policies (24/7)
            var targetMinutes = await ResolveSlaTargetMinutesAsync(priority, ct);
            var slaDueAt = now.AddMinutes(targetMinutes);

            // 3. Auto-Assign theo nhóm chuyên môn (Specialties) + ít tải nhất (Least-Loaded)
            Guid? assignedUserId = null;
            string? assignedUserName = null;
            if (autoAssign)
            {
                var assignee = await SelectBestAssigneeAsync(category, ct);
                if (assignee != null)
                {
                    assignedUserId = assignee.Id;
                    assignedUserName = string.IsNullOrWhiteSpace(assignee.FullName) ? assignee.Username : assignee.FullName;
                }
            }

            var ticket = new Ticket
            {
                MachineName = safeMachine,
                UserName = safeUser,
                Description = safeDesc,
                Status = TicketStatus.Open,
                Priority = priority,
                Category = category,
                TriageSource = triageSource,
                AssignedToUserId = assignedUserId,
                AssignedToName = assignedUserName,
                CreatedAt = now,
                SlaDueAt = slaDueAt
            };

            _db.Tickets.Add(ticket);
            await _db.SaveChangesAsync(ct);

            _logger.LogInformation(
                "[TICKET] #{Id} từ {MachineName} ({UserName}) | {Priority}/{Category} ({Source}) | SLA: {SlaDue:HH:mm} | Gán: {Assignee}",
                ticket.Id, ticket.MachineName, ticket.UserName, ticket.Priority, ticket.Category,
                ticket.TriageSource, ticket.SlaDueAt, ticket.AssignedToName ?? "Chưa gán");

            return ToDto(ticket);
        }

        public async Task<List<TicketDto>> GetActiveAsync(CancellationToken ct = default)
        {
            var tickets = await _db.Tickets
                .AsNoTracking()
                .Where(t => t.Status != TicketStatus.Resolved)
                .OrderByDescending(t => t.IsEscalated)
                .ThenByDescending(t => t.Priority)
                .ThenBy(t => t.SlaDueAt ?? DateTime.MaxValue)
                .ThenByDescending(t => t.CreatedAt)
                .ToListAsync(ct);

            return tickets.Select(ToDto).ToList();
        }

        public async Task<TicketDto?> GetByIdAsync(int ticketId, CancellationToken ct = default)
        {
            var ticket = await _db.Tickets
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.Id == ticketId, ct);

            return ticket == null ? null : ToDto(ticket);
        }

        public async Task<TicketDto?> UpdateTriageAsync(int ticketId, UpdateTicketTriageRequest request, CancellationToken ct = default)
        {
            var ticket = await _db.Tickets.FindAsync(new object[] { ticketId }, ct);
            if (ticket == null) return null;

            if (Enum.TryParse<TicketPriority>(request.Priority, true, out var parsedPriority))
                ticket.Priority = parsedPriority;

            if (Enum.TryParse<TicketCategory>(request.Category, true, out var parsedCategory))
                ticket.Category = parsedCategory;

            ticket.TriageSource = "Manual";

            if (request.RecalculateSla && ticket.Status != TicketStatus.Resolved)
            {
                var targetMinutes = await ResolveSlaTargetMinutesAsync(ticket.Priority, ct);
                ticket.SlaDueAt = ticket.CreatedAt.AddMinutes(targetMinutes);
                if (ticket.SlaDueAt > DateTime.UtcNow)
                {
                    ticket.SlaWarningSentAt = null;
                }
            }

            await _db.SaveChangesAsync(ct);
            return ToDto(ticket);
        }

        public async Task<List<TicketDto>> RecordFirstResponseByMachineAsync(string machineName, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(machineName)) return new List<TicketDto>();
            var normalized = machineName.Trim().ToLowerInvariant();
            var now = DateTime.UtcNow;

            var tickets = await _db.Tickets
                .Where(t => t.Status != TicketStatus.Resolved
                         && t.FirstResponseAt == null
                         && t.MachineName.ToLower() == normalized)
                .ToListAsync(ct);

            if (tickets.Count == 0) return new List<TicketDto>();

            foreach (var t in tickets)
            {
                t.FirstResponseAt = now;
                if (t.Status == TicketStatus.Open)
                {
                    t.Status = TicketStatus.InProgress;
                }
            }

            await _db.SaveChangesAsync(ct);
            return tickets.Select(ToDto).ToList();
        }

        public async Task<TicketDto?> RateTicketAsync(
            int ticketId,
            string machineName,
            int rating,
            string? comment = null,
            string? target = "IT",
            CancellationToken ct = default)
        {
            if (rating < 1 || rating > 5)
            {
                throw new ArgumentOutOfRangeException(nameof(rating), "Điểm đánh giá phải từ 1 đến 5 sao.");
            }

            var ticket = await _db.Tickets.FindAsync(new object[] { ticketId }, ct);
            if (ticket == null) return null;

            if (!string.IsNullOrWhiteSpace(machineName) &&
                !ticket.MachineName.Equals(machineName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (ticket.Status != TicketStatus.Resolved)
            {
                return null;
            }

            var normalizedTarget = (target ?? "IT").Trim().ToUpperInvariant() switch
            {
                "AI" => "AI",
                "BOTH" => "Both",
                _ => "IT"
            };

            var cleanComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
            if (cleanComment != null && cleanComment.Length > 500)
            {
                cleanComment = cleanComment[..500];
            }

            ticket.SatisfactionRating = rating;
            ticket.SatisfactionComment = cleanComment;
            ticket.SatisfactionTarget = normalizedTarget;
            ticket.RatedAt = DateTime.UtcNow;

            await _db.SaveChangesAsync(ct);

            _logger.LogInformation("[CSAT] Ticket #{Id} ({MachineName}) được đánh giá {Rating}/5 ({Target})",
                ticket.Id, ticket.MachineName, rating, normalizedTarget);

            return ToDto(ticket);
        }

        public async Task<CsatSummaryDto> GetCsatSummaryAsync(int days = 30, CancellationToken ct = default)
        {
            var cutoff = days > 0 ? DateTime.UtcNow.AddDays(-days) : DateTime.MinValue;

            var rated = await _db.Tickets
                .AsNoTracking()
                .Where(t => t.SatisfactionRating.HasValue && (t.RatedAt ?? t.CreatedAt) >= cutoff)
                .OrderByDescending(t => t.RatedAt ?? t.CreatedAt)
                .ToListAsync(ct);

            var itRated = rated.Where(t => t.SatisfactionTarget is null or "IT" or "Both").ToList();
            var aiRated = rated.Where(t => t.SatisfactionTarget is "AI" or "Both").ToList();

            return new CsatSummaryDto
            {
                PeriodDays = days,
                TotalRatedTickets = rated.Count,
                AverageRating = rated.Count > 0 ? Math.Round(rated.Average(t => t.SatisfactionRating!.Value), 2) : null,
                ItAverageRating = itRated.Count > 0 ? Math.Round(itRated.Average(t => t.SatisfactionRating!.Value), 2) : null,
                AiAverageRating = aiRated.Count > 0 ? Math.Round(aiRated.Average(t => t.SatisfactionRating!.Value), 2) : null,
                ItRatedCount = itRated.Count,
                AiRatedCount = aiRated.Count,
                FiveStarCount = rated.Count(t => t.SatisfactionRating == 5),
                FourStarCount = rated.Count(t => t.SatisfactionRating == 4),
                ThreeStarCount = rated.Count(t => t.SatisfactionRating == 3),
                TwoStarCount = rated.Count(t => t.SatisfactionRating == 2),
                OneStarCount = rated.Count(t => t.SatisfactionRating == 1),
                RecentRatings = rated.Take(30).Select(ToDto).ToList()
            };
        }

        public async Task<ActionLogDto?> ResolveAsync(int ticketId, string resolvedBy = "IT Admin", Guid? resolvedByUserId = null, CancellationToken ct = default)
        {
            var ticket = await _db.Tickets.FindAsync(new object[] { ticketId }, ct);
            if (ticket == null || ticket.Status == TicketStatus.Resolved) return null;

            var now = DateTime.UtcNow;
            ticket.Status = TicketStatus.Resolved;
            ticket.FirstResponseAt ??= now;
            ticket.ResolvedAt = now;
            ticket.ResolvedByUserId = resolvedByUserId;
            ticket.ResolvedByName = resolvedBy;

            // Ghi nhật ký trong cùng 1 transaction (1 lần SaveChanges)
            var cmdText = $"Hoàn tất Ticket #{ticket.Id} ({ticket.Description})";
            if (cmdText.Length > 250) cmdText = cmdText[..247] + "...";

            var log = new ActionLog
            {
                TargetMachine = ticket.MachineName,
                CommandName = cmdText,
                ExecutedBy = resolvedBy,
                ExecutedByUserId = resolvedByUserId,
                ExecutedAt = now
            };
            _db.ActionLogs.Add(log);

            await _db.SaveChangesAsync(ct);

            return ActionLogService.ToDto(log);
        }

        public async Task<TicketDto?> AssignAsync(int ticketId, Guid? assignedToUserId, CancellationToken ct = default)
        {
            var ticket = await _db.Tickets.FindAsync(new object[] { ticketId }, ct);
            if (ticket == null) return null;

            if (assignedToUserId.HasValue)
            {
                var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == assignedToUserId.Value, ct);
                if (user == null) return null;
                ticket.AssignedToUserId = user.Id;
                ticket.AssignedToName = string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName;
                ticket.FirstResponseAt ??= DateTime.UtcNow;
                if (ticket.Status == TicketStatus.Open)
                {
                    ticket.Status = TicketStatus.InProgress;
                }
            }
            else
            {
                ticket.AssignedToUserId = null;
                ticket.AssignedToName = null;
            }

            await _db.SaveChangesAsync(ct);
            return ToDto(ticket);
        }

        public async Task<bool> MarkAsReadAsync(int ticketId, CancellationToken ct = default)
        {
            var ticket = await _db.Tickets.FindAsync(new object[] { ticketId }, ct);
            if (ticket == null) return false;

            if (!ticket.IsRead)
            {
                ticket.IsRead = true;
                await _db.SaveChangesAsync(ct);
            }

            return true;
        }

        public async Task<int> MarkAllAsReadAsync(CancellationToken ct = default)
        {
            return await _db.Tickets
                .Where(t => !t.IsRead)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsRead, true), ct);
        }

        private async Task<int> ResolveSlaTargetMinutesAsync(TicketPriority priority, CancellationToken ct)
        {
            if (_slaAlertService != null)
            {
                var map = await _slaAlertService.GetSlaPolicyMapAsync(ct);
                if (map.TryGetValue(priority, out var policy))
                    return policy.TargetMinutes;
            }
            else
            {
                var fromDb = await _db.SlaPolicies.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Priority == priority, ct);
                if (fromDb != null) return fromDb.TargetMinutes;
            }

            return priority switch
            {
                TicketPriority.Critical => 30,
                TicketPriority.High => 120,
                TicketPriority.Low => 1440,
                _ => 480
            };
        }

        private async Task<User?> SelectBestAssigneeAsync(TicketCategory category, CancellationToken ct)
        {
            var activeUsers = await _db.Users
                .AsNoTracking()
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                .Where(u => u.IsActive)
                .ToListAsync(ct);

            var eligible = activeUsers
                .Where(u => u.UserRoles.Any(ur =>
                    ur.Role != null &&
                    AuthService.ParsePermissions(ur.Role.PermissionsJson)
                        .Contains(Permissions.TicketsManage, StringComparer.OrdinalIgnoreCase)))
                .ToList();

            if (eligible.Count == 0) return null;

            // Tính tải hiện tại (số ticket chưa đóng đang gán cho mỗi IT)
            var activeLoads = await _db.Tickets
                .AsNoTracking()
                .Where(t => t.Status != TicketStatus.Resolved && t.AssignedToUserId.HasValue)
                .GroupBy(t => t.AssignedToUserId!.Value)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

            var categoryName = category.ToString();

            // Ưu tiên nhóm chuyên môn khớp Category; nếu có nhiều người cùng chuyên môn thì chọn ít tải nhất
            var specialists = eligible
                .Where(u => AuthService.ParseSpecialties(u.SpecialtiesJson)
                    .Contains(categoryName, StringComparer.OrdinalIgnoreCase))
                .ToList();

            var pool = specialists.Count > 0 ? specialists : eligible;

            // Ưu tiên Technician trước SuperAdmin khi tải bằng nhau (để SuperAdmin dành cho escalation)
            return pool
                .OrderBy(u => activeLoads.GetValueOrDefault(u.Id, 0))
                .ThenBy(u => u.UserRoles.Any(ur =>
                    string.Equals(ur.Role?.Name, Permissions.SystemRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase)) ? 1 : 0)
                .ThenBy(u => u.Username, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        internal static TicketDto ToDto(Ticket t) => new()
        {
            Id = t.Id,
            MachineName = t.MachineName,
            UserName = t.UserName,
            Description = t.Description,
            Status = t.Status.ToString(),
            Priority = t.Priority.ToString(),
            Category = t.Category.ToString(),
            TriageSource = t.TriageSource,
            IsRead = t.IsRead,
            AssignedToUserId = t.AssignedToUserId,
            AssignedToName = t.AssignedToName,
            ResolvedByUserId = t.ResolvedByUserId,
            ResolvedByName = t.ResolvedByName,
            FirstResponseAt = t.FirstResponseAt,
            SlaDueAt = t.SlaDueAt,
            SlaWarningSentAt = t.SlaWarningSentAt,
            IsEscalated = t.IsEscalated,
            EscalatedAt = t.EscalatedAt,
            EscalatedToUserId = t.EscalatedToUserId,
            EscalatedToName = t.EscalatedToName,
            ResolvedAt = t.ResolvedAt,
            SatisfactionRating = t.SatisfactionRating,
            SatisfactionComment = t.SatisfactionComment,
            SatisfactionTarget = t.SatisfactionTarget,
            RatedAt = t.RatedAt,
            CreatedAt = t.CreatedAt
        };
    }
}
