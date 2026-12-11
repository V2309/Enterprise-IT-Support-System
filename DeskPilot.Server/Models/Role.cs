using System;
using System.Collections.Generic;

namespace DeskPilot.Server.Models
{
    /// <summary>
    /// Vai trò RBAC kèm danh sách quyền chi tiết (lưu dạng JSON array các mã permission).
    /// </summary>
    public class Role
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string PermissionsJson { get; set; } = "[]";
        public bool IsSystem { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
    }
}
