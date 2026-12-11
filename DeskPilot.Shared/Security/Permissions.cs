using System;
using System.Collections.Generic;
using System.Linq;

namespace DeskPilot.Shared.Security
{
    public sealed record PermissionDefinition(string Code, string Name, string Group, string Description);

    /// <summary>
    /// Danh mục quyền chi tiết (Permission-based RBAC) dùng chung giữa Server và Admin UI.
    /// </summary>
    public static class Permissions
    {
        public const string DashboardView = "dashboard.view";
        public const string TicketsView = "tickets.view";
        public const string TicketsManage = "tickets.manage";
        public const string RemoteExecute = "remote.execute";
        public const string ChatReply = "chat.reply";
        public const string AssetsView = "assets.view";
        public const string AssetsManage = "assets.manage";
        public const string KnowledgeManage = "knowledge.manage";
        public const string AiCopilot = "ai.copilot";
        public const string UsersManage = "users.manage";
        public const string RolesManage = "roles.manage";
        public const string AlertsManage = "alerts.manage";

        public static class SystemRoles
        {
            public const string SuperAdmin = "SuperAdmin";
            public const string Technician = "Technician";
        }

        public static readonly IReadOnlyList<PermissionDefinition> AllDefinitions = new List<PermissionDefinition>
        {
            new(DashboardView, "Xem tổng quan & máy trạm", "Giám sát", "Xem Dashboard, danh sách máy trạm, thông số phần cứng và Action Logs."),
            new(TicketsView, "Xem phiếu sự cố", "Sự cố", "Xem danh sách ticket hỗ trợ từ máy trạm."),
            new(TicketsManage, "Xử lý phiếu sự cố", "Sự cố", "Gán người xử lý, đánh dấu đã đọc và hoàn tất (resolve) ticket."),
            new(RemoteExecute, "Điều khiển từ xa", "Vận hành", "Gửi lệnh Runbook từ xa và đóng tiến trình trên Task Manager máy trạm."),
            new(ChatReply, "Trò chuyện hỗ trợ", "Hỗ trợ", "Xem lịch sử chat, trả lời nhân viên và tải ảnh hỗ trợ."),
            new(AssetsView, "Xem tài sản & bảo trì", "Tài sản IT", "Xem danh sách Thiết bị, Công cụ, Bảo trì và Mượn trả."),
            new(AssetsManage, "Quản lý tài sản & bảo trì", "Tài sản IT", "Thêm, sửa, xóa, import Thiết bị, Công cụ, Bảo trì và Mượn trả."),
            new(KnowledgeManage, "Quản lý kho kiến thức (RAG)", "Tri thức & AI", "Thêm, sửa, xóa bài viết SOP/FAQ và truy vấn RAG."),
            new(AiCopilot, "Sử dụng AI Copilot", "Tri thức & AI", "Gửi lệnh tiếng Việt tự nhiên cho AI Copilot và xem lịch sử Trace."),
            new(UsersManage, "Quản lý tài khoản", "Hệ thống", "Tạo, sửa, khóa tài khoản IT và gán vai trò cho người dùng."),
            new(RolesManage, "Quản lý vai trò & quyền", "Hệ thống", "Tạo, sửa, xóa vai trò tùy chỉnh và cấu hình danh sách quyền động."),
            new(AlertsManage, "Quản lý Cảnh báo & SLA", "Giám sát", "Cấu hình Alert Rules, Tự phục hồi (Auto-Remediation), Chính sách SLA và kênh Email Outbound.")
        };

        public static readonly IReadOnlySet<string> ValidCodes = new HashSet<string>(
            AllDefinitions.Select(p => p.Code),
            StringComparer.OrdinalIgnoreCase);

        public static readonly IReadOnlyList<string> SuperAdminDefaults =
            AllDefinitions.Select(p => p.Code).ToList();

        public static readonly IReadOnlyList<string> TechnicianDefaults = new List<string>
        {
            DashboardView,
            TicketsView,
            TicketsManage,
            RemoteExecute,
            ChatReply,
            AssetsView,
            AssetsManage,
            KnowledgeManage,
            AiCopilot,
            AlertsManage
        };

        public static List<string> Sanitize(IEnumerable<string>? permissions)
        {
            if (permissions == null) return new List<string>();
            return permissions
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .Where(p => ValidCodes.Contains(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
