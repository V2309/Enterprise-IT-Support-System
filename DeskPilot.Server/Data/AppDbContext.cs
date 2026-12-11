using DeskPilot.Server.Models;
using Microsoft.EntityFrameworkCore;

namespace DeskPilot.Server.Data
{
    // Lớp DbContext quản lý kết nối và các bảng PostgreSQL
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        // Bảng lưu danh sách thiết bị và trạng thái mới nhất
        public DbSet<Machine> Machines => Set<Machine>();

        // Bảng lưu danh sách ticket hỗ trợ
        public DbSet<Ticket> Tickets => Set<Ticket>();

        // Bảng lưu lịch sử thực thi lệnh (Audit Log)
        public DbSet<ActionLog> ActionLogs => Set<ActionLog>();

        // Bảng quản lý danh mục thiết bị CNTT (IT Assets)
        public DbSet<Device> Devices => Set<Device>();

        // Bảng quản lý danh mục công cụ / script kỹ thuật (IT Tools)
        public DbSet<Tool> Tools => Set<Tool>();

        // Bảng lập kế hoạch và lịch bảo trì định kỳ thiết bị CNTT
        public DbSet<MaintenanceSchedule> MaintenanceSchedules => Set<MaintenanceSchedule>();

        // Bảng lưu lịch sử tin nhắn chat giữa IT và máy trạm
        public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();

        // Bảng quản lý mượn / trả thiết bị CNTT
        public DbSet<DeviceBorrowRecord> DeviceBorrowRecords => Set<DeviceBorrowRecord>();

        // Bảng lưu Idempotency key cho các hành động AI đã duyệt
        public DbSet<AiIdempotencyRecord> AiIdempotencyRecords => Set<AiIdempotencyRecord>();

        // Bảng lưu lịch sử trace & token/latency của AI Agent
        public DbSet<AiAgentTrace> AiAgentTraces => Set<AiAgentTrace>();

        // Bảng lưu bộ nhớ ngữ nghĩa dài hạn theo máy / toàn hệ thống
        public DbSet<AiMemoryNote> AiMemoryNotes => Set<AiMemoryNote>();

        // Bảng lưu kho kiến thức IT nội bộ (SOP/FAQ) và các đoạn vector cho Hybrid RAG
        public DbSet<KnowledgeArticle> KnowledgeArticles => Set<KnowledgeArticle>();
        public DbSet<KnowledgeChunk> KnowledgeChunks => Set<KnowledgeChunk>();

        // Bảng xác thực & phân quyền RBAC (Users, Roles, UserRoles)
        public DbSet<User> Users => Set<User>();
        public DbSet<Role> Roles => Set<Role>();
        public DbSet<UserRole> UserRoles => Set<UserRole>();

        // Bảng chính sách SLA, Alert Rules, Nhật ký cảnh báo & Kênh thông báo Outbound (Feature #63 & #64)
        public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();
        public DbSet<AlertRule> AlertRules => Set<AlertRule>();
        public DbSet<AlertEvent> AlertEvents => Set<AlertEvent>();
        public DbSet<NotificationChannel> NotificationChannels => Set<NotificationChannel>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Tự động nạp cấu hình Fluent API từ Data/Configuration
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

            modelBuilder.Entity<AiIdempotencyRecord>(e =>
            {
                e.HasIndex(x => x.IdempotencyKey).IsUnique();
                e.HasIndex(x => x.ExpiresAt);
            });

            modelBuilder.Entity<AiAgentTrace>(e =>
            {
                e.HasIndex(x => x.TraceId);
                e.HasIndex(x => x.CreatedAt);
            });

            modelBuilder.Entity<AiMemoryNote>(e =>
            {
                e.HasIndex(x => new { x.ScopeKey, x.UpdatedAt });
            });

            modelBuilder.Entity<KnowledgeArticle>(e =>
            {
                e.HasIndex(x => new { x.IsActive, x.Category });
                e.HasIndex(x => x.UpdatedAt);
                e.HasMany(x => x.Chunks)
                 .WithOne(c => c.Article)
                 .HasForeignKey(c => c.ArticleId)
                 .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<KnowledgeChunk>(e =>
            {
                e.HasIndex(x => new { x.ArticleId, x.ChunkIndex });
                e.HasIndex(x => x.EmbeddingModel);
            });
        }
    }
}