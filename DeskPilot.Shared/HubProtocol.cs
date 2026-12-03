using System;
using System.Collections.Generic;

namespace DeskPilot.Shared
{
    // Danh sách lệnh điều khiển từ xa hợp lệ (dùng chung cho Server / Client / Admin)
    public static class RemoteCommands
    {
        public const string RestartSpooler = "RestartSpooler";
        public const string FlushDns = "FlushDns";
        public const string ClearTempFiles = "ClearTempFiles";
        public const string ResetNetwork = "ResetNetwork";
        public const string KillProcessPrefix = "KillProcess:";

        // Danh sách tiến trình hệ thống trọng yếu hoặc của chính DeskPilot không cho phép Kill từ xa
        private static readonly HashSet<string> ProtectedProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "Idle",
            "System",
            "Registry",
            "Memory Compression",
            "smss",
            "csrss",
            "wininit",
            "services",
            "lsass",
            "svchost",
            "winlogon",
            "dwm",
            "fontdrvhost",
            "explorer",
            "spoolsv",
            "sihost",
            "taskhostw",
            "DeskPilot.Client",
            "DeskPilot.Server",
            "DeskPilot.Admin",
            "DeskPilot.Admin.Avalonia"
        };

        public static bool IsProtectedProcessName(string? processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return true;
            var cleaned = StripExeSuffix(processName.Trim());
            return ProtectedProcessNames.Contains(cleaned);
        }

        // Định dạng lệnh đóng tiến trình an toàn kèm tên tiến trình để chống PID reuse
        public static string FormatKillProcess(int pid, string? processName = null)
        {
            if (pid <= 4) throw new ArgumentOutOfRangeException(nameof(pid), "PID không hợp lệ.");

            var safeName = SanitizeProcessName(processName);
            return string.IsNullOrEmpty(safeName)
                ? $"{KillProcessPrefix}{pid}"
                : $"{KillProcessPrefix}{pid}:{safeName}";
        }

        public static bool TryParseKillProcess(string? commandName, out int pid, out string? expectedProcessName)
        {
            pid = 0;
            expectedProcessName = null;

            if (string.IsNullOrWhiteSpace(commandName)) return false;
            var trimmed = commandName.Trim();
            if (!trimmed.StartsWith(KillProcessPrefix, StringComparison.OrdinalIgnoreCase)) return false;

            var payload = trimmed[KillProcessPrefix.Length..].Trim();
            if (payload.Length == 0) return false;

            var colonIdx = payload.IndexOf(':');
            var pidPart = colonIdx >= 0 ? payload[..colonIdx].Trim() : payload;
            var namePart = colonIdx >= 0 ? payload[(colonIdx + 1)..].Trim() : null;

            if (!int.TryParse(pidPart, out var parsedPid) || parsedPid <= 4)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(namePart))
            {
                var sanitized = SanitizeProcessName(namePart);
                if (string.IsNullOrEmpty(sanitized) || !sanitized.Equals(StripExeSuffix(namePart), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (IsProtectedProcessName(sanitized))
                {
                    return false;
                }

                expectedProcessName = sanitized;
            }

            pid = parsedPid;
            return true;
        }

        // Chuẩn hóa tên lệnh (chấp nhận alias cũ như "FixPrint", "FlushDNS" và lệnh KillProcess:<pid>[:<name>]).
        // Trả về null nếu không hợp lệ hoặc vi phạm danh sách bảo vệ.
        public static string? Normalize(string? commandName)
        {
            if (string.IsNullOrWhiteSpace(commandName)) return null;
            var trimmed = commandName.Trim();

            if (TryParseKillProcess(trimmed, out var pid, out var procName))
            {
                return FormatKillProcess(pid, procName);
            }

            return trimmed.ToLowerInvariant() switch
            {
                "restartspooler" or "fixprint" => RestartSpooler,
                "flushdns" => FlushDns,
                "cleartempfiles" or "cleartemp" or "cleantemp" => ClearTempFiles,
                "resetnetwork" or "fixnetwork" => ResetNetwork,
                _ => null
            };
        }

        public static string GetDisplayName(string? commandName)
        {
            if (string.IsNullOrWhiteSpace(commandName)) return string.Empty;

            if (TryParseKillProcess(commandName, out var pid, out var procName))
            {
                return string.IsNullOrEmpty(procName)
                    ? $"Đóng tiến trình (PID {pid})"
                    : $"Đóng tiến trình {procName} (PID {pid})";
            }

            return Normalize(commandName) switch
            {
                RestartSpooler => "Khởi động lại Print Spooler",
                FlushDns => "Làm mới DNS (Flush DNS)",
                ClearTempFiles => "Dọn dẹp file tạm (%TEMP%)",
                ResetNetwork => "Làm mới kết nối mạng",
                _ => commandName.Trim()
            };
        }

        private static string StripExeSuffix(string name) =>
            name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

        private static string? SanitizeProcessName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            var stripped = StripExeSuffix(name.Trim());
            if (stripped.Length is 0 or > 80) return null;

            foreach (var ch in stripped)
            {
                if (!(char.IsLetterOrDigit(ch) || ch is '.' or '_' or '-' or ' '))
                {
                    return null;
                }
            }

            return stripped;
        }
    }

    // Tên các HTTP header dùng khi kết nối SignalR Hub
    public static class HubHeaders
    {
        public const string ApiKey = "X-Api-Key";
        public const string MachineName = "X-Machine-Name";
        public const string OperatorName = "X-Operator-Name";
    }
}
