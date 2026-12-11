using System;

namespace DeskPilot.Server.Models
{
    /// <summary>
    /// Bảng trung gian n-n giữa User và Role (cho phép 1 người dùng có nhiều vai trò).
    /// </summary>
    public class UserRole
    {
        public Guid UserId { get; set; }
        public User User { get; set; } = null!;

        public Guid RoleId { get; set; }
        public Role Role { get; set; } = null!;

        public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    }
}
