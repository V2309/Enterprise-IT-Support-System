using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Client.Services
{
    public class HardwareMonitorService
    {
        private const int MaxTopProcesses = 8;

        private static readonly string SystemDrive =
            Path.GetPathRoot(Environment.SystemDirectory) is { Length: > 0 } root ? root : "C:\\";

        private ulong _prevIdleTime;
        private ulong _prevKernelTime;
        private ulong _prevUserTime;

        private readonly Dictionary<int, (TimeSpan CpuTime, DateTime SampledAtUtc)> _prevProcessSamples = new();

        public MachineStatusDto GetCurrentStatus()
        {
            var status = new MachineStatusDto
            {
                MachineName = Environment.MachineName,
                UserName = Environment.UserName,
                IsOnline = true,
                LastSeen = DateTime.UtcNow
            };

            // 1. Lấy thông tin dung lượng ổ hệ thống (ổ cài Windows, thường là C:)
            try
            {
                var driveC = new DriveInfo(SystemDrive);
                if (driveC.IsReady)
                {
                    double total = Math.Round(driveC.TotalSize / (1024.0 * 1024 * 1024), 0);
                    double free = Math.Round(driveC.AvailableFreeSpace / (1024.0 * 1024 * 1024), 0);
                    double used = total - free;
                    status.TotalDiskSpaceGB = total;
                    status.FreeDiskSpaceGB = free;
                    status.DiskUsagePercent = total > 0 ? Math.Round((used / total) * 100, 0) : 0;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HardwareMonitor] Failed to read disk info: {ex.Message}");
                status.FreeDiskSpaceGB = -1;
            }

            // 2. Lấy RAM chi tiết từ Windows API
            try
            {
                var memStatus = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(memStatus))
                {
                    status.RamUsagePercent = memStatus.dwMemoryLoad;
                    status.TotalRamGB = Math.Round(memStatus.ullTotalPhys / (1024.0 * 1024 * 1024), 1);
                    status.UsedRamGB = Math.Round((memStatus.ullTotalPhys - memStatus.ullAvailPhys) / (1024.0 * 1024 * 1024), 1);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HardwareMonitor] Failed to read memory status: {ex.Message}");
            }

            // 3. Đo tải CPU
            status.CpuUsagePercent = GetCpuUsage();

            // 4. Kiểm tra trạng thái dịch vụ Print Spooler (Máy in)
            try
            {
                using var spooler = new ServiceController("Spooler");
                status.SpoolerStatus = spooler.Status.ToString();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HardwareMonitor] Failed to query Spooler service: {ex.Message}");
                status.SpoolerStatus = "Unknown";
            }

            // 5. Thu thập danh sách Top tiến trình tiêu thụ CPU / RAM nhiều nhất
            status.TopProcesses = GetTopProcesses();

            return status;
        }

        private List<ProcessInfoDto> GetTopProcesses()
        {
            var results = new List<ProcessInfoDto>(64);
            var nextSamples = new Dictionary<int, (TimeSpan CpuTime, DateTime SampledAtUtc)>();
            var nowUtc = DateTime.UtcNow;
            int coreCount = Math.Max(1, Environment.ProcessorCount);

            Process[] processes;
            try
            {
                processes = Process.GetProcesses();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HardwareMonitor] Failed to enumerate processes: {ex.Message}");
                return results;
            }

            foreach (var proc in processes)
            {
                try
                {
                    int pid = proc.Id;
                    if (pid <= 4) continue;

                    string name = proc.ProcessName;
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    double memoryMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);
                    if (memoryMb < 5.0) continue;

                    double cpuPercent = 0.0;
                    try
                    {
                        var totalProcTime = proc.TotalProcessorTime;
                        nextSamples[pid] = (totalProcTime, nowUtc);

                        if (_prevProcessSamples.TryGetValue(pid, out var prev))
                        {
                            double elapsedMs = (nowUtc - prev.SampledAtUtc).TotalMilliseconds;
                            double cpuDeltaMs = (totalProcTime - prev.CpuTime).TotalMilliseconds;
                            if (elapsedMs > 100 && cpuDeltaMs >= 0)
                            {
                                cpuPercent = Math.Clamp(Math.Round((cpuDeltaMs / (elapsedMs * coreCount)) * 100.0, 1), 0.0, 100.0);
                            }
                        }
                    }
                    catch
                    {
                        // Một số tiến trình hệ thống không cho đọc TotalProcessorTime khi không chạy quyền Admin
                    }

                    string windowTitle = string.Empty;
                    try
                    {
                        windowTitle = proc.MainWindowTitle ?? string.Empty;
                        if (windowTitle.Length > 80) windowTitle = windowTitle[..80] + "…";
                    }
                    catch
                    {
                        // Bỏ qua nếu tiến trình vừa thoát
                    }

                    results.Add(new ProcessInfoDto
                    {
                        Pid = pid,
                        Name = name,
                        WindowTitle = windowTitle,
                        CpuPercent = cpuPercent,
                        MemoryMB = memoryMb,
                        IsProtected = pid == Environment.ProcessId || RemoteCommands.IsProtectedProcessName(name)
                    });
                }
                catch
                {
                    // Bỏ qua tiến trình đã kết thúc trong lúc quét
                }
                finally
                {
                    proc.Dispose();
                }
            }

            _prevProcessSamples.Clear();
            foreach (var kvp in nextSamples)
            {
                _prevProcessSamples[kvp.Key] = kvp.Value;
            }

            return results
                .OrderByDescending(p => (p.CpuPercent * 15.0) + p.MemoryMB)
                .Take(MaxTopProcesses)
                .ToList();
        }

        private double GetCpuUsage()
        {
            try
            {
                if (GetSystemTimes(out var idle, out var kernel, out var user))
                {
                    ulong currentIdle = ((ulong)idle.dwHighDateTime << 32) | (uint)idle.dwLowDateTime;
                    ulong currentKernel = ((ulong)kernel.dwHighDateTime << 32) | (uint)kernel.dwLowDateTime;
                    ulong currentUser = ((ulong)user.dwHighDateTime << 32) | (uint)user.dwLowDateTime;

                    if (_prevKernelTime != 0)
                    {
                        ulong idleDiff = currentIdle - _prevIdleTime;
                        ulong kernelDiff = currentKernel - _prevKernelTime;
                        ulong userDiff = currentUser - _prevUserTime;
                        ulong totalDiff = kernelDiff + userDiff;

                        if (totalDiff > 0)
                        {
                            double cpu = (1.0 - ((double)idleDiff / totalDiff)) * 100.0;
                            _prevIdleTime = currentIdle;
                            _prevKernelTime = currentKernel;
                            _prevUserTime = currentUser;
                            return Math.Max(0, Math.Min(100, Math.Round(cpu, 0)));
                        }
                    }

                    _prevIdleTime = currentIdle;
                    _prevKernelTime = currentKernel;
                    _prevUserTime = currentUser;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[HardwareMonitor] Failed to sample CPU usage: {ex.Message}");
            }
            return 0.0; // Lần đo đầu tiên chưa có mẫu trước đó để so sánh
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out System.Runtime.InteropServices.ComTypes.FILETIME lpIdleTime, out System.Runtime.InteropServices.ComTypes.FILETIME lpKernelTime, out System.Runtime.InteropServices.ComTypes.FILETIME lpUserTime);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX() { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(this); }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto, SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx([System.Runtime.InteropServices.In, System.Runtime.InteropServices.Out] MEMORYSTATUSEX lpBuffer);
    }
}
