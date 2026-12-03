using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using DeskPilot.Client.Helpers;
using DeskPilot.Client.Models;
using DeskPilot.Client.Services;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Client.ViewModels
{
    public sealed class DashboardViewModel : ViewModelBase
    {
        private readonly HardwareMonitorService _monitorService;
        private readonly SignalRClientService _signalRService;
        private readonly RunbookExecutor _runbookExecutor;
        private readonly ClientSettings _settings;
        private readonly DispatcherTimer _timer = new();

        private string _machineName = Environment.MachineName;
        private string _userName = Environment.UserName;
        private double _ramPercent;
        private string _ramDetail = "0.0 / 0.0 GB";
        private double _cpuPercent;
        private string _cpuDetail = "0% / 100%";
        private double _diskPercent;
        private string _diskDetail = "0 / 0 GB";
        private bool _isHealthWarning;
        private string _ticketIssueText = string.Empty;
        private bool _isAutoFixRunning;

        public DashboardViewModel(
            HardwareMonitorService monitorService,
            SignalRClientService signalRService,
            RunbookExecutor runbookExecutor,
            ClientSettings settings)
        {
            _monitorService = monitorService;
            _signalRService = signalRService;
            _runbookExecutor = runbookExecutor;
            _settings = settings;

            ReportPrinterCommand = new AsyncRelayCommand(_ =>
                SendQuickTicketAsync("Kẹt máy in", "Lỗi máy in, không in được tài liệu"));
            ReportNetworkCommand = new AsyncRelayCommand(_ =>
                SendQuickTicketAsync("Mất mạng", "Không có kết nối Internet / mạng nội bộ"));
            ReportSlowCommand = new AsyncRelayCommand(_ =>
                SendQuickTicketAsync("Máy chậm", "Hiệu suất máy tính thấp, ứng dụng bị đơ giật"));

            SendTicketCommand = new AsyncRelayCommand(_ => SendCustomTicketAsync());
            AutoFixCommand = new AsyncRelayCommand(_ => RunAutoFixAsync(), _ => !IsAutoFixRunning);
            BorrowDeviceCommand = new RelayCommand(_ => OpenBorrowPortal());

            _timer.Interval = TimeSpan.FromSeconds(_settings.HeartbeatIntervalSeconds);
            _timer.Tick += async (_, _) => await TickHandlerAsync();
        }

        public string MachineName
        {
            get => _machineName;
            private set => SetProperty(ref _machineName, value);
        }

        public string UserName
        {
            get => _userName;
            private set => SetProperty(ref _userName, value);
        }

        public double RamPercent
        {
            get => _ramPercent;
            private set => SetProperty(ref _ramPercent, value);
        }

        public string RamDetail
        {
            get => _ramDetail;
            private set => SetProperty(ref _ramDetail, value);
        }

        public double CpuPercent
        {
            get => _cpuPercent;
            private set => SetProperty(ref _cpuPercent, value);
        }

        public string CpuDetail
        {
            get => _cpuDetail;
            private set => SetProperty(ref _cpuDetail, value);
        }

        public double DiskPercent
        {
            get => _diskPercent;
            private set => SetProperty(ref _diskPercent, value);
        }

        public string DiskDetail
        {
            get => _diskDetail;
            private set => SetProperty(ref _diskDetail, value);
        }

        public bool IsHealthWarning
        {
            get => _isHealthWarning;
            private set
            {
                if (SetProperty(ref _isHealthWarning, value))
                {
                    OnPropertyChanged(nameof(OverallStatusText));
                }
            }
        }

        public string OverallStatusText => IsHealthWarning ? "● Cần kiểm tra" : "● Hoạt động tốt";

        public string TicketIssueText
        {
            get => _ticketIssueText;
            set
            {
                if (SetProperty(ref _ticketIssueText, value))
                {
                    OnPropertyChanged(nameof(IsTicketIssueEmpty));
                }
            }
        }

        public bool IsTicketIssueEmpty => string.IsNullOrEmpty(TicketIssueText);

        public bool IsAutoFixRunning
        {
            get => _isAutoFixRunning;
            private set
            {
                if (SetProperty(ref _isAutoFixRunning, value))
                {
                    ((AsyncRelayCommand)AutoFixCommand).RaiseCanExecuteChanged();
                }
            }
        }

        public ICommand ReportPrinterCommand { get; }
        public ICommand ReportNetworkCommand { get; }
        public ICommand ReportSlowCommand { get; }
        public ICommand SendTicketCommand { get; }
        public ICommand AutoFixCommand { get; }
        public ICommand BorrowDeviceCommand { get; }

        public event Action<string, string, MessageBoxImage>? MessageBoxRequested;

        public void Start()
        {
            UpdateHardwareInfo();
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
        }

        public void OpenBorrowPortal()
        {
            try
            {
                var portalUrl = _settings.PortalUrl;
                var separator = portalUrl.Contains('?') ? "&" : "?";
                var fullUrl = $"{portalUrl}{separator}machineId={Uri.EscapeDataString(MachineName)}&user={Uri.EscapeDataString(UserName)}";

                Process.Start(new ProcessStartInfo
                {
                    FileName = fullUrl,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBoxRequested?.Invoke(
                    $"Không thể mở trình duyệt Web Portal: {ex.Message}",
                    "Lỗi Mở Trình Duyệt",
                    MessageBoxImage.Warning);
            }
        }

        private void UpdateHardwareInfo()
        {
            var status = _monitorService.GetCurrentStatus();
            ApplyStatus(status);
        }

        private async Task TickHandlerAsync()
        {
            var status = _monitorService.GetCurrentStatus();
            ApplyStatus(status);
            await _signalRService.SendHeartbeatAsync(status);
        }

        private void ApplyStatus(MachineStatusDto status)
        {
            MachineName = status.MachineName;
            UserName = status.UserName;

            RamPercent = status.RamUsagePercent;
            RamDetail = $"{status.UsedRamGB:0.0} / {status.TotalRamGB:0.0} GB";

            CpuPercent = status.CpuUsagePercent;
            CpuDetail = $"{Math.Round(status.CpuUsagePercent)}% / 100%";

            DiskPercent = status.DiskUsagePercent;
            double usedDisk = Math.Max(0, status.TotalDiskSpaceGB - status.FreeDiskSpaceGB);
            DiskDetail = $"{usedDisk:0} / {status.TotalDiskSpaceGB:0} GB";

            IsHealthWarning = status.RamUsagePercent >= AppConstants.HealthThresholds.OverallRamWarningPercent
                || status.FreeDiskSpaceGB < AppConstants.HealthThresholds.MinFreeDiskGb
                || status.CpuUsagePercent >= AppConstants.HealthThresholds.OverallCpuWarningPercent;
        }

        private async Task SendQuickTicketAsync(string title, string description)
        {
            try
            {
                await _signalRService.SendTicketAsync($"[{title}] {description}");
                MessageBoxRequested?.Invoke(
                    $"Đã gửi thông báo lỗi '{title}' tới IT thành công!\nKỹ thuật viên sẽ hỗ trợ bạn sớm nhất.",
                    "Gửi Yêu Cầu Thành Công",
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBoxRequested?.Invoke(
                    $"Không thể gửi phiếu hỗ trợ: {ex.Message}",
                    "Lỗi Kết Nối",
                    MessageBoxImage.Error);
            }
        }

        private async Task SendCustomTicketAsync()
        {
            var issueText = TicketIssueText.Trim();
            if (string.IsNullOrEmpty(issueText))
            {
                MessageBoxRequested?.Invoke(
                    "Vui lòng nhập mô tả sự cố trước khi gửi!",
                    "Thông Báo",
                    MessageBoxImage.Warning);
                return;
            }

            try
            {
                await _signalRService.SendTicketAsync(issueText);
                TicketIssueText = string.Empty;
                MessageBoxRequested?.Invoke(
                    "Đã gửi yêu cầu hỗ trợ đến IT thành công!",
                    "Thành Công",
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBoxRequested?.Invoke(
                    $"Không thể gửi phiếu: {ex.Message}",
                    "Lỗi Kết Nối",
                    MessageBoxImage.Error);
            }
        }

        private async Task RunAutoFixAsync()
        {
            IsAutoFixRunning = true;
            try
            {
                var printTask = _runbookExecutor.RestartPrintSpoolerAsync();
                var dnsTask = _runbookExecutor.FlushDnsAsync();
                var tempTask = _runbookExecutor.ClearTempFilesAsync();
                var results = await Task.WhenAll(printTask, dnsTask, tempTask);

                static string Line(CommandResult r) => $"{(r.IsSuccess ? "✓" : "✗")} {r.Message}";
                bool allOk = Array.TrueForAll(results, r => r.IsSuccess);

                MessageBoxRequested?.Invoke(
                    "Kết quả tự động kiểm tra và chạy Runbook sửa lỗi:\n" +
                    Line(results[0]) + "\n" +
                    Line(results[1]) + "\n" +
                    Line(results[2]),
                    "Tự Chẩn Đoán & Sửa Nhanh",
                    allOk ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                MessageBoxRequested?.Invoke(
                    $"Có lỗi trong quá trình tự sửa: {ex.Message}",
                    "Thông Báo",
                    MessageBoxImage.Warning);
            }
            finally
            {
                IsAutoFixRunning = false;
            }
        }
    }
}
