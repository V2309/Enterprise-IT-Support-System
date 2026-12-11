using DeskPilot.Server.Security;
using DeskPilot.Server.Services;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Server.Services.Chat;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DeskPilot.Server.Hubs
{
    public class SupportHub : Hub
    {
        // Nhóm chứa toàn bộ kết nối của ứng dụng IT Admin
        public const string AdminsGroup = "admins";

        // Mỗi máy trạm có 1 nhóm riêng => lệnh chỉ gửi đúng tới máy đích
        public static string MachineGroup(string machineName) => $"machine:{machineName.ToUpperInvariant()}";

        private const string RoleKey = "role";
        private const string MachineKey = "machine";
        private const string OperatorKey = "operator";
        private const string AuthContextKey = "auth_context";
        private const int MaxDescriptionLength = 2000;

        private readonly ITicketService _ticketService;
        private readonly IActionLogService _actionLogService;
        private readonly IChatService _chatService;
        private readonly ChatDispatchService _chatDispatch;
        private readonly AiChatOrchestrator _aiOrchestrator;
        private readonly AdminActionDispatcher _adminDispatcher;
        private readonly MachineStateCache _machineCache;
        private readonly ApiKeyValidator _apiKeyValidator;
        private readonly ILogger<SupportHub> _logger;

        public SupportHub(
            ITicketService ticketService,
            IActionLogService actionLogService,
            IChatService chatService,
            ChatDispatchService chatDispatch,
            AiChatOrchestrator aiOrchestrator,
            AdminActionDispatcher adminDispatcher,
            MachineStateCache machineCache,
            ApiKeyValidator apiKeyValidator,
            ILogger<SupportHub> logger)
        {
            _ticketService = ticketService;
            _actionLogService = actionLogService;
            _chatService = chatService;
            _chatDispatch = chatDispatch;
            _aiOrchestrator = aiOrchestrator;
            _adminDispatcher = adminDispatcher;
            _machineCache = machineCache;
            _apiKeyValidator = apiKeyValidator;
            _logger = logger;
        }

        // Xác định vai trò kết nối (JWT Bearer hoặc API Key) và đưa vào nhóm tương ứng
        public override async Task OnConnectedAsync()
        {
            var http = Context.GetHttpContext();
            var auth = http is null ? new AuthRequestContext() : ApiKeyMiddlewareExtensions.ResolveAuthContext(http);

            if (auth.ClientRole == ClientRole.Admin)
            {
                Context.Items[RoleKey] = ClientRole.Admin;
                Context.Items[OperatorKey] = auth.OperatorName;
                Context.Items[AuthContextKey] = auth;
                await Groups.AddToGroupAsync(Context.ConnectionId, AdminsGroup);
            }
            else if (auth.ClientRole == ClientRole.Agent)
            {
                var machineName = http!.Request.Headers[HubHeaders.MachineName].ToString().Trim();
                if (string.IsNullOrEmpty(machineName) || machineName.Length > 100)
                {
                    Context.Abort();
                    return;
                }

                Context.Items[RoleKey] = ClientRole.Agent;
                Context.Items[MachineKey] = machineName;
                Context.Items[AuthContextKey] = auth;
                await Groups.AddToGroupAsync(Context.ConnectionId, MachineGroup(machineName));
            }
            else
            {
                Context.Abort();
                return;
            }

            await base.OnConnectedAsync();
        }

        // ===================== AGENT (máy trạm) =====================

        // 1. Nhận nhịp tim từ Client -> cập nhật cache RAM -> báo cho Admin
        public async Task SendHeartbeat(MachineStatusDto status)
        {
            var machineName = RequireAgent();

            // Không tin tên máy client tự khai trong payload, dùng tên đã xác thực lúc kết nối
            status.MachineName = machineName;

            var snapshot = _machineCache.Upsert(status);
            await Clients.Group(AdminsGroup).SendAsync("ReceiveMachineStatus", snapshot);
        }

        // 2. Client gửi ticket báo sự cố -> Lưu PostgreSQL -> Báo sang Admin
        public async Task CreateTicket(string machineName, string userName, string description)
        {
            var authenticatedMachine = RequireAgent();

            description = (description ?? string.Empty).Trim();
            if (description.Length == 0) throw new HubException("Nội dung sự cố không được để trống.");
            if (description.Length > MaxDescriptionLength) description = description[..MaxDescriptionLength];

            _logger.LogInformation("[TICKET NHẬN ĐƯỢC] Từ máy: {MachineName} - User: {UserName}", authenticatedMachine, userName);

            var ticket = await _ticketService.CreateAsync(authenticatedMachine, userName, description);
            await Clients.Group(AdminsGroup).SendAsync("ReceiveNewTicket", ticket);
        }

        // 3. Nhận báo cáo kết quả thực thi từ Client
        public async Task ReportCommandResult(string machineName, string commandName, bool isSuccess, string message)
        {
            var authenticatedMachine = RequireAgent();

            _logger.LogInformation("[ACTION RESULT] Máy {MachineName} thực thi lệnh {CommandName}: {Result} - {Message}",
                authenticatedMachine, commandName, isSuccess ? "THÀNH CÔNG" : "THẤT BẠI", message);

            await Clients.Group(AdminsGroup).SendAsync("ReceiveCommandFeedback", authenticatedMachine, commandName, isSuccess, message);
        }

        // 3.1 Nhân viên gửi tin nhắn Chat tới IT Admin (hỗ trợ kèm ảnh ImageKit)
        public async Task<ChatMessageDto> SendChatMessage(string senderName, string message, string? imageUrl = null)
        {
            var machineName = RequireAgent();
            var chatDto = await _chatDispatch.SendAndBroadcastAsync(
                machineName, senderName, message, imageUrl, isFromAdmin: false);

            // Kích hoạt AI L1 Support Agent chạy ngầm trả lời nhân viên (không chặn UI)
            _aiOrchestrator.EnqueueReply(machineName, chatDto.SenderName, chatDto.Message, chatDto.ImageUrl);

            return chatDto;
        }

        // 3.2 Máy trạm lấy lại lịch sử chat của chính máy mình
        public async Task<List<ChatMessageDto>> GetMyChatHistory(int count = 50)
        {
            var machineName = RequireAgent();
            return await _chatService.GetHistoryAsync(machineName, count);
        }

        // 3.3 Nhân viên gửi đánh giá hài lòng sau hỗ trợ (CSAT 1–5 sao) khi Ticket đóng
        public async Task<TicketDto> SubmitTicketRating(int ticketId, int rating, string? comment = null, string? target = "IT")
        {
            var machineName = RequireAgent();
            if (rating < 1 || rating > 5)
            {
                throw new HubException("Điểm đánh giá phải từ 1 đến 5 sao.");
            }

            var updated = await _ticketService.RateTicketAsync(ticketId, machineName, rating, comment, target);
            if (updated == null)
            {
                throw new HubException($"Không thể lưu đánh giá cho Ticket #{ticketId}.");
            }

            await Clients.Group(AdminsGroup).SendAsync("ReceiveTicketRating", updated);
            return updated;
        }

        // 3.4 Máy trạm báo kết quả chụp màn hình từ xa (đồng ý kèm ảnh hoặc từ chối)
        public async Task ReportScreenshotResult(RemoteScreenshotResponseDto response)
        {
            var authenticatedMachine = RequireAgent();
            if (response == null) return;

            response.MachineName = authenticatedMachine;
            response.RespondedAtUtc = DateTime.UtcNow;

            _logger.LogInformation(
                "[REMOTE SCREENSHOT] Máy {MachineName} ({UserName}) phản hồi yêu cầu {RequestId}: Approved={Approved}",
                authenticatedMachine, response.UserName, response.RequestId, response.Approved);

            await Clients.Group(AdminsGroup).SendAsync("ReceiveScreenshotResult", response);
        }

        // ===================== ADMIN =====================

        // 4. Admin phát lệnh xuống đúng máy Client và ghi nhật ký lệnh
        public async Task SendCommandToClient(string targetMachineName, string commandName)
        {
            var auth = RequireAdminPermission(Permissions.RemoteExecute);
            await _adminDispatcher.SendCommandOrThrowAsync(targetMachineName, commandName, auth.OperatorName, operatorUserId: auth.UserId);
        }

        // 5. Lấy danh sách máy trạm (kể cả máy đang offline) cho Admin khi vừa mở ứng dụng
        public List<MachineStatusDto> GetMachines()
        {
            RequireAdminPermission(Permissions.DashboardView);
            return _machineCache.GetAll();
        }

        // 6. Lấy danh sách các Ticket chưa đóng
        public async Task<List<TicketDto>> GetActiveTickets()
        {
            RequireAdminPermission(Permissions.TicketsView, Permissions.DashboardView);
            return await _ticketService.GetActiveAsync();
        }

        // 7. Đánh dấu hoàn tất một Ticket, lưu vào PostgreSQL và ghi nhật ký thao tác
        public async Task ResolveTicket(int ticketId)
        {
            var auth = RequireAdminPermission(Permissions.TicketsManage);
            await _adminDispatcher.ResolveTicketAsync(ticketId, auth.OperatorName, operatorUserId: auth.UserId);
        }

        // 8. Lấy danh sách 20 lệnh can thiệp gần nhất
        public async Task<List<ActionLogDto>> GetRecentActionLogs()
        {
            RequireAdminPermission(Permissions.DashboardView);
            return await _actionLogService.GetRecentAsync(20);
        }

        // 9. IT Admin trả lời tin nhắn tới một máy cụ thể (hỗ trợ kèm ảnh ImageKit)
        public async Task<ChatMessageDto> ReplyChatMessage(string targetMachineName, string message, string? imageUrl = null)
        {
            var auth = RequireAdminPermission(Permissions.ChatReply);
            return await _chatDispatch.SendAndBroadcastAsync(
                targetMachineName, auth.OperatorName, message, imageUrl, isFromAdmin: true);
        }

        // 10. Admin lấy lịch sử chat của một máy trạm
        public async Task<List<ChatMessageDto>> GetChatHistory(string machineName, int count = 50)
        {
            RequireAdminPermission(Permissions.ChatReply, Permissions.DashboardView);
            return await _chatService.GetHistoryAsync(machineName, count);
        }

        // 11. Admin lấy danh sách các cuộc hội thoại
        public async Task<List<ChatConversationDto>> GetChatConversations()
        {
            RequireAdminPermission(Permissions.ChatReply, Permissions.DashboardView);
            var convs = await _chatService.GetConversationsAsync();
            foreach (var c in convs)
            {
                c.IsOnline = _machineCache.IsOnline(c.MachineName);
            }
            return convs;
        }

        // 12. Admin gửi yêu cầu chụp màn hình từ xa có xin phép tới máy trạm
        public async Task<RemoteScreenshotRequestDto> RequestRemoteScreenshot(string targetMachineName, string? reason = null)
        {
            var auth = RequireAdminPermission(Permissions.RemoteExecute);

            if (string.IsNullOrWhiteSpace(targetMachineName) || !_machineCache.IsOnline(targetMachineName))
            {
                throw new HubException($"Máy {targetMachineName} đang offline, không thể yêu cầu chụp màn hình.");
            }

            var request = new RemoteScreenshotRequestDto
            {
                RequestId = System.Guid.NewGuid().ToString("N"),
                TargetMachineName = targetMachineName.Trim(),
                RequestedBy = auth.OperatorName,
                Reason = string.IsNullOrWhiteSpace(reason) ? "Hỗ trợ kiểm tra lỗi hiển thị trên màn hình" : reason.Trim(),
                RequestedAtUtc = System.DateTime.UtcNow
            };

            var log = await _actionLogService.CreateAsync(
                request.TargetMachineName,
                "Yêu cầu chụp màn hình từ xa (có xin phép)",
                auth.OperatorName,
                auth.UserId);

            await Clients.Group(AdminsGroup).SendAsync("ReceiveNewActionLog", log);
            await Clients.Group(MachineGroup(request.TargetMachineName)).SendAsync("RequestScreenshotConsent", request);

            _logger.LogInformation(
                "[REMOTE SCREENSHOT] {Operator} gửi yêu cầu {RequestId} tới máy {MachineName}",
                auth.OperatorName, request.RequestId, request.TargetMachineName);

            return request;
        }

        // ===================== Helpers =====================

        private string RequireAgent()
        {
            if (Context.Items.TryGetValue(RoleKey, out var role) && role is ClientRole.Agent
                && Context.Items[MachineKey] is string machine)
            {
                return machine;
            }
            throw new HubException("Không có quyền: chỉ Agent máy trạm được gọi chức năng này.");
        }

        private AuthRequestContext RequireAdminPermission(params string[] requiredPermissions)
        {
            if (Context.Items.TryGetValue(AuthContextKey, out var obj)
                && obj is AuthRequestContext auth
                && auth.ClientRole == ClientRole.Admin)
            {
                if (!auth.HasAnyPermission(requiredPermissions))
                {
                    throw new HubException($"Bạn không có quyền thực hiện thao tác này (yêu cầu: {string.Join(" hoặc ", requiredPermissions)}).");
                }
                return auth;
            }
            throw new HubException("Không có quyền: chỉ IT Admin được gọi chức năng này.");
        }
    }
}
