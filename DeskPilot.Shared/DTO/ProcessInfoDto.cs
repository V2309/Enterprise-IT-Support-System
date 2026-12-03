using System;

namespace DeskPilot.Shared.DTO
{
    public class ProcessInfoDto
    {
        public int Pid { get; set; }
        public string Name { get; set; } = string.Empty;
        public string WindowTitle { get; set; } = string.Empty;
        public double CpuPercent { get; set; }
        public double MemoryMB { get; set; }
        public bool IsProtected { get; set; }

        public string CpuDisplay => $"{CpuPercent:0.0}%";

        public string MemoryDisplay => MemoryMB >= 1024
            ? $"{MemoryMB / 1024.0:0.00} GB"
            : $"{MemoryMB:0} MB";

        public string DisplaySubtitle => !string.IsNullOrWhiteSpace(WindowTitle)
            ? $"PID {Pid} • {WindowTitle}"
            : $"PID {Pid}";

        public ProcessInfoDto Clone() => new()
        {
            Pid = Pid,
            Name = Name,
            WindowTitle = WindowTitle,
            CpuPercent = CpuPercent,
            MemoryMB = MemoryMB,
            IsProtected = IsProtected
        };
    }
}
