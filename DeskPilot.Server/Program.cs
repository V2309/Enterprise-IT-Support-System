using DeskPilot.Server.Data;
using DeskPilot.Server.Hubs;
using DeskPilot.Server.Security;
using DeskPilot.Server.Services;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Server.Services.AlertsSla;
using DeskPilot.Server.Services.Auth;
using DeskPilot.Server.Services.Background;
using DeskPilot.Server.Services.Knowledge;
using DeskPilot.Server.Services.Notifications;
using DeskPilot.Server.Services.Reports;
using DeskPilot.Server.Services.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

var builder = WebApplication.CreateBuilder(args);

// 0. File cấu hình bí mật cục bộ (đã nằm trong .gitignore). Biến môi trường vẫn được ưu tiên cao nhất.
builder.Configuration
    .AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

// 1. Cấu hình kết nối PostgreSQL qua Npgsql với chuẩn đặt tên snake_case
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Thiếu ConnectionStrings:DefaultConnection. Khai báo trong appsettings.local.json, user-secrets " +
        "hoặc biến môi trường ConnectionStrings__DefaultConnection.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString)
           .UseSnakeCaseNamingConvention()
           .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

// 2. Xác thực kép: JWT Bearer (RBAC Users/Roles) + API key (Agent / tương thích ngược)
builder.Services.Configure<ApiKeyOptions>(builder.Configuration.GetSection(ApiKeyOptions.SectionName));
var apiKeyOptions = builder.Configuration.GetSection(ApiKeyOptions.SectionName).Get<ApiKeyOptions>() ?? new ApiKeyOptions();
builder.Services.AddSingleton(new ApiKeyValidator(apiKeyOptions));

var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
builder.Services.AddSingleton(new JwtTokenService(jwtOptions, apiKeyOptions));
builder.Services.AddScoped<IAuthService, AuthService>();

// 3. Đăng ký các nghiệp vụ logic (Services) vào DI Container
builder.Services.AddSingleton<MachineStateCache>();
builder.Services.AddScoped<IMachineService, MachineService>();
builder.Services.AddScoped<ITicketTriageService, TicketTriageService>();
builder.Services.AddScoped<ISlaAlertService, SlaAlertService>();
builder.Services.Configure<EmailNotificationOptions>(builder.Configuration.GetSection(EmailNotificationOptions.SectionName));
builder.Services.AddScoped<SmtpEmailNotificationSender>();
builder.Services.AddScoped<INotificationChannelSender>(sp => sp.GetRequiredService<SmtpEmailNotificationSender>());
builder.Services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
builder.Services.AddScoped<ITicketService, TicketService>();
builder.Services.AddScoped<IActionLogService, ActionLogService>();
builder.Services.AddScoped<IDeviceService, DeviceService>();
builder.Services.AddScoped<IToolService, ToolService>();
builder.Services.AddScoped<IMaintenanceService, MaintenanceService>();
builder.Services.AddScoped<IDeviceBorrowService, DeviceBorrowService>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IChatService, DeskPilot.Server.Services.Chat.ChatService>();
builder.Services.AddScoped<DeskPilot.Server.Services.Chat.ChatDispatchService>();
builder.Services.AddSingleton<AiChatOrchestrator>();

// Cấu hình ImageKit và dịch vụ upload ảnh lên Cloud Storage
builder.Services.Configure<ImageKitOptions>(builder.Configuration.GetSection(ImageKitOptions.SectionName));
builder.Services.AddHttpClient<IImageStorageService, ImageKitStorageService>();

// Cấu hình Gemini AI Agent & OpenAI Fallback (Feature #48, #49 & #53)
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection(GeminiOptions.SectionName));
builder.Services.Configure<OpenAiOptions>(builder.Configuration.GetSection(OpenAiOptions.SectionName));
builder.Services.Configure<DeskPilot.Server.Services.Knowledge.TavilyOptions>(
    builder.Configuration.GetSection(DeskPilot.Server.Services.Knowledge.TavilyOptions.SectionName));
builder.Services.AddHttpClient<DeskPilot.Server.Services.Knowledge.TavilySearchService>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddHttpClient<OpenAiFallbackClient>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddHttpClient<GeminiHttpClient>(c =>
{
    c.Timeout = TimeSpan.FromSeconds(60);
});
builder.Services.AddScoped<ClientSupportAgent>();
builder.Services.AddScoped<AdminCopilotAgent>();
builder.Services.AddScoped<AdminActionDispatcher>();
builder.Services.AddScoped<IAiPersistenceService, AiPersistenceService>();
builder.Services.AddSingleton<KnowledgeSearchIndex>();
builder.Services.AddScoped<IKnowledgeBaseService, KnowledgeBaseService>();
builder.Services.AddScoped<IAiAgentService, GeminiAiAgentService>();

// 4. Đăng ký dịch vụ SignalR và cấu hình CORS
// Admin/Client là ứng dụng desktop (không gửi Origin) nên CORS chỉ cần cho các origin web được khai báo.
builder.Services.AddSignalR();
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
        else
        {
            policy.SetIsOriginAllowed(_ => true)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
    });
});

// 5. Đăng ký Controller tiếp nhận REST API
builder.Services.AddControllers();

// 6. Tiến trình chạy ngầm: giám sát heartbeat + nhắc lịch bảo trì/bảo hành/mượn trả + RAG + SLA + Alert Rules
builder.Services.AddHostedService<HeartbeatMonitorService>();
builder.Services.AddHostedService<KnowledgeEmbeddingSyncService>();
builder.Services.AddSingleton<MaintenanceWarrantyReminderService>();
builder.Services.AddSingleton<IMaintenanceReminderRunner>(sp => sp.GetRequiredService<MaintenanceWarrantyReminderService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<MaintenanceWarrantyReminderService>());
builder.Services.AddSingleton<SlaMonitorService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<SlaMonitorService>());
builder.Services.AddHostedService<ProactiveAlertMonitorService>();

var app = builder.Build();

// 7. Tự động migrate (nếu được bật) và seed vai trò/tài khoản quản trị RBAC mặc định
using (var scope = app.Services.CreateScope())
{
    if (app.Configuration.GetValue("Database:MigrateOnStartup", app.Environment.IsDevelopment()))
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.Migrate();
    }

    var authService = scope.ServiceProvider.GetRequiredService<IAuthService>();
    await authService.SeedDefaultsAsync();

    var slaAlertService = scope.ServiceProvider.GetRequiredService<ISlaAlertService>();
    await slaAlertService.EnsureSeedDefaultsAsync();
}

// 8. Kích hoạt Middleware, CORS, xác thực API key và định tuyến
const string HubPath = "/supportHub";
app.UseRouting();
app.UseCors();
app.UseApiKeyProtection(HubPath);
app.MapControllers();

// 9. Đăng ký Endpoint cho SignalR Hub
app.MapHub<SupportHub>(HubPath);

// 10. Endpoint kiểm tra nhanh tình trạng Server trên trình duyệt
app.MapGet("/", () => "DeskPilot Server is running with PostgreSQL...");

app.Run();