using DeskPilot.Shared.DTO;
using DeskPilot.Admin.Avalonia.Services;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        private readonly ConcurrentDictionary<string, DateTime> _lastAlertTimes = new();
        private readonly ConcurrentDictionary<string, List<MetricPoint>> _machineHistories = new();
        private readonly List<MetricPoint> _fleetHistory = new();
        private DateTime _lastFleetSampleAt = DateTime.MinValue;

        public ObservableCollection<MachineStatusDto> Machines { get; set; } = new();
        public ObservableCollection<MachineStatusDto> FilteredMachines { get; set; } = new();

        public int OnlineCount => Machines.Count(m => m.IsOnline);
        public int OfflineCount => Machines.Count(m => !m.IsOnline);
        public int TotalMachinesCount => Machines.Count;

        public event Action<string>? OnMetricsHistoryUpdated;
        public event Action? OnFleetMetricsUpdated;

        public List<MetricPoint> GetFleetMetricsHistory()
        {
            lock (_fleetHistory)
            {
                if (_fleetHistory.Count == 0)
                {
                    var sample = BuildCurrentFleetSample();
                    if (sample != null) _fleetHistory.Add(sample);
                }
                return new List<MetricPoint>(_fleetHistory);
            }
        }

        private MetricPoint? BuildCurrentFleetSample()
        {
            var online = Machines.Where(m => m.IsOnline).ToList();
            if (online.Count == 0) return null;

            double avgCpu = Math.Round(online.Average(m => m.CpuUsagePercent), 1);
            double avgRam = Math.Round(online.Average(m => m.RamUsagePercent), 1);
            double avgDisk = Math.Round(online.Average(m =>
                m.DiskUsagePercent > 0
                    ? m.DiskUsagePercent
                    : (m.TotalDiskSpaceGB > 0 ? (m.TotalDiskSpaceGB - m.FreeDiskSpaceGB) / m.TotalDiskSpaceGB * 100.0 : 0.0)), 1);
            double avgFreeDisk = Math.Round(online.Average(m => m.FreeDiskSpaceGB), 1);

            return new MetricPoint
            {
                Timestamp = DateTime.Now,
                CpuUsagePercent = avgCpu,
                RamUsagePercent = avgRam,
                DiskUsagePercent = avgDisk,
                FreeDiskSpaceGB = avgFreeDisk
            };
        }

        private void AppendFleetMetricSample()
        {
            var now = DateTime.Now;
            if ((now - _lastFleetSampleAt).TotalSeconds < 2.2) return;

            var sample = BuildCurrentFleetSample();
            if (sample == null) return;

            lock (_fleetHistory)
            {
                _lastFleetSampleAt = now;
                _fleetHistory.Add(sample);
                if (_fleetHistory.Count > 30)
                {
                    _fleetHistory.RemoveAt(0);
                }
            }

            OnFleetMetricsUpdated?.Invoke();
        }

        public List<MetricPoint> GetMetricsHistory(string machineName, double fallbackRam = 0.0, double fallbackDisk = 0.0)
        {
            var history = _machineHistories.GetOrAdd(machineName, _ => new List<MetricPoint>());
            lock (history)
            {
                if (history.Count == 0 && (fallbackRam > 0 || fallbackDisk > 0))
                {
                    var machine = Machines.FirstOrDefault(m => m.MachineName.Equals(machineName, StringComparison.OrdinalIgnoreCase));
                    history.Add(new MetricPoint
                    {
                        Timestamp = DateTime.Now,
                        RamUsagePercent = fallbackRam,
                        DiskUsagePercent = fallbackDisk,
                        CpuUsagePercent = machine?.CpuUsagePercent ?? 0.0,
                        FreeDiskSpaceGB = machine?.FreeDiskSpaceGB ?? 0.0
                    });
                }
                return new List<MetricPoint>(history);
            }
        }

        public void AppendMetricPoint(MachineStatusDto status)
        {
            var history = _machineHistories.GetOrAdd(status.MachineName, _ => new List<MetricPoint>());
            lock (history)
            {
                double diskPercent = status.DiskUsagePercent > 0 ? status.DiskUsagePercent :
                    (status.TotalDiskSpaceGB > 0 ? Math.Round((status.TotalDiskSpaceGB - status.FreeDiskSpaceGB) / status.TotalDiskSpaceGB * 100, 1) : 0.0);

                history.Add(new MetricPoint
                {
                    Timestamp = DateTime.Now,
                    RamUsagePercent = status.RamUsagePercent,
                    DiskUsagePercent = diskPercent,
                    CpuUsagePercent = status.CpuUsagePercent,
                    FreeDiskSpaceGB = status.FreeDiskSpaceGB
                });

                if (history.Count > 40)
                {
                    history.RemoveAt(0);
                }
            }
            OnMetricsHistoryUpdated?.Invoke(status.MachineName);
            AppendFleetMetricSample();
        }

        private static void ApplyStatus(MachineStatusDto target, MachineStatusDto source)
        {
            target.UserName = source.UserName;
            target.RamUsagePercent = source.RamUsagePercent;
            target.CpuUsagePercent = source.CpuUsagePercent;
            target.TotalRamGB = source.TotalRamGB;
            target.UsedRamGB = source.UsedRamGB;
            target.TotalDiskSpaceGB = source.TotalDiskSpaceGB;
            target.FreeDiskSpaceGB = source.FreeDiskSpaceGB;
            target.DiskUsagePercent = source.DiskUsagePercent;
            target.SpoolerStatus = source.SpoolerStatus;
            target.StatusMessage = source.StatusMessage;
            target.IsOnline = source.IsOnline;
            target.IsCritical = source.IsCritical;
            target.LastSeen = source.LastSeen;
            target.TopProcesses = source.TopProcesses ?? new List<ProcessInfoDto>();
        }

        private MachineStatusDto? FindMachine(string machineName) =>
            Machines.FirstOrDefault(m => m.MachineName.Equals(machineName, StringComparison.OrdinalIgnoreCase));

        private void UpdateCounts()
        {
            OnPropertyChanged(nameof(OnlineCount));
            OnPropertyChanged(nameof(OfflineCount));
            OnPropertyChanged(nameof(TotalMachinesCount));
        }

        public void FilterMachines()
        {
            FilteredMachines.Clear();
            var query = SearchText.Trim().ToLowerInvariant();

            foreach (var m in Machines)
            {
                if (string.IsNullOrEmpty(query) ||
                    m.MachineName.ToLowerInvariant().Contains(query) ||
                    m.UserName.ToLowerInvariant().Contains(query))
                {
                    FilteredMachines.Add(m);
                }
            }
        }

        private void CheckAndAlertResourceThreshold(MachineStatusDto status)
        {
            bool isHighRam = status.RamUsagePercent >= 85;
            bool isLowDisk = status.FreeDiskSpaceGB <= 5;

            if (!isHighRam && !isLowDisk) return;

            if (_lastAlertTimes.TryGetValue(status.MachineName, out var lastTime)
                && (DateTime.Now - lastTime).TotalMinutes < 2)
            {
                return;
            }

            _lastAlertTimes[status.MachineName] = DateTime.Now;

            string alertTitle = $"[CẢNH BÁO TÀI NGUYÊN] Máy: {status.MachineName}";
            string alertContent;

            if (isHighRam && isLowDisk)
            {
                alertContent = $"RAM quá tải ({status.RamUsagePercent:F1}%) VÀ Ổ C sắp đầy (còn {status.FreeDiskSpaceGB:F1} GB)!";
            }
            else if (isHighRam)
            {
                alertContent = $"RAM đang chạm ngưỡng nguy hiểm: {status.RamUsagePercent:F1}%!";
            }
            else
            {
                alertContent = $"Dung lượng ổ C sắp cạn: còn {status.FreeDiskSpaceGB:F1} GB!";
            }

            NotificationHelper.Show(alertTitle, alertContent);
            AddNotification(status.MachineName, status.UserName, alertContent, "Cảnh báo", "#d97706", "#fffbeb", "#b45309");
        }
    }
}
