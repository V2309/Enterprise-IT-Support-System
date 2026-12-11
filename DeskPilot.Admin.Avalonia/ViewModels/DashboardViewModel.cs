using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public class IncidentFeedItem
    {
        public string TimeStr { get; set; } = DateTime.Now.ToString("HH:mm");
        public string MachineName { get; set; } = "";
        public string UserName { get; set; } = "";
        public string Title { get; set; } = "";
        public string Tag { get; set; } = "Hệ thống";
        public string TagBackground { get; set; } = "#eff6ff";
        public string TagForeground { get; set; } = "#2563eb";
        public string DotColor { get; set; } = "#2563eb";
        public string IconSymbol { get; set; } = "Info20";
        public int? TicketId { get; set; }
    }

    public class MetricPoint
    {
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public string TimeLabel => Timestamp.ToString("HH:mm:ss");
        public double RamUsagePercent { get; set; }
        public double DiskUsagePercent { get; set; }
        public double CpuUsagePercent { get; set; }
        public double FreeDiskSpaceGB { get; set; }
    }

    /// <summary>
    /// ViewModel trung tâm (Core) quản lý kết nối SignalR, điều hướng Tab và khởi tạo hệ thống.
    /// Các logic theo từng module được tách thành các file partial:
    /// - DashboardViewModel.Machines.cs    (Giám sát máy trạm & thông số tài nguyên)
    /// - DashboardViewModel.Tickets.cs     (Quản lý sự cố & Live feed)
    /// - DashboardViewModel.Actions.cs     (Lệnh điều khiển từ xa & Action logs)
    /// - DashboardViewModel.Chat.cs        (Kênh trò chuyện thời gian thực)
    /// - DashboardViewModel.Devices.cs     (Quản lý thiết bị CNTT)
    /// - DashboardViewModel.Tools.cs       (Quản lý công cụ kỹ thuật)
    /// - DashboardViewModel.Maintenance.cs (Kế hoạch & lịch bảo trì định kỳ)
    /// </summary>
    public partial class DashboardViewModel : INotifyPropertyChanged
    {
        private readonly string _serverUrl;
        private readonly string _apiKey;
        private readonly AdminApiClient _apiClient;
        private readonly SupportHubService _hubService;

        public AiCopilotViewModel AiCopilot { get; }

        public event PropertyChangedEventHandler? PropertyChanged;

        public Task<AdminAiQueryResponse> SendAiCommandAsync(string prompt, CancellationToken ct = default)
            => AiCopilot.SendCommandAsync(prompt, ct);

        public Task<AdminAiExecuteActionResult> ExecuteAiActionAsync(AdminAiPendingAction action, CancellationToken ct = default)
            => AiCopilot.ExecuteActionAsync(action, ct);
        protected void OnPropertyChanged([CallerMemberName] string? name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        // ================= ĐIỀU HƯỚNG SPA & TABS =================
        private object? _currentView;
        public object? CurrentView
        {
            get => _currentView;
            set
            {
                if (_currentView != value)
                {
                    _currentView = value;
                    OnPropertyChanged();
                }
            }
        }

        private string _currentTab = "Dashboard";
        public string CurrentTab
        {
            get => _currentTab;
            set
            {
                if (_currentTab != value)
                {
                    _currentTab = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(IsDashboardActive));
                    OnPropertyChanged(nameof(IsTicketsActive));
                    OnPropertyChanged(nameof(IsLogsActive));
                    OnPropertyChanged(nameof(IsChatActive));
                    OnPropertyChanged(nameof(IsDevicesActive));
                    OnPropertyChanged(nameof(IsToolsActive));
                    OnPropertyChanged(nameof(IsMaintenanceActive));
                    OnPropertyChanged(nameof(IsDeviceBorrowActive));
                    OnPropertyChanged(nameof(IsKnowledgeActive));
                    OnPropertyChanged(nameof(IsRbacActive));
                    OnPropertyChanged(nameof(IsAlertsSlaActive));
                }
            }
        }

        public bool IsDashboardActive => CurrentTab == "Dashboard";
        public bool IsTicketsActive => CurrentTab == "Tickets";
        public bool IsLogsActive => CurrentTab == "Logs";
        public bool IsChatActive => CurrentTab == "Chat";
        public bool IsDevicesActive => CurrentTab == "Devices";
        public bool IsToolsActive => CurrentTab == "Tools";
        public bool IsMaintenanceActive => CurrentTab == "Maintenance";
        public bool IsDeviceBorrowActive => CurrentTab == "DeviceBorrow";
        public bool IsKnowledgeActive => CurrentTab == "Knowledge";

        private string _searchText = "";
        public string SearchText
        {
            get => _searchText;
            set
            {
                if (_searchText != value)
                {
                    _searchText = value;
                    OnPropertyChanged();
                    FilterMachines();
                }
            }
        }

        private string _selectedDepartment = "Tất cả phòng ban";
        public string SelectedDepartment
        {
            get => _selectedDepartment;
            set
            {
                if (_selectedDepartment != value)
                {
                    _selectedDepartment = value;
                    OnPropertyChanged();
                }
            }
        }

        public PagedListState<DeviceDto, DeviceRow> DevicesPager { get; }
        public PagedListState<ToolDto, ToolRow> ToolsPager { get; }
        public PagedListState<MaintenanceScheduleDto, MaintenanceRow> MaintenancePager { get; }
        public PagedListState<DeviceBorrowRecordDto, BorrowRow> DeviceBorrowsPager { get; }
        public PagedListState<TicketDto, TicketRow> TicketsPager { get; }
        public PagedListState<ActionLogDto, ActionLogRow> ActionLogsPager { get; }

        // Top-5 collections for lightweight Overview rendering
        public System.Collections.ObjectModel.ObservableCollection<MachineStatusDto> OverviewMachines { get; } = new();
        public System.Collections.ObjectModel.ObservableCollection<TicketDto> OverviewTickets { get; } = new();
        public System.Collections.ObjectModel.ObservableCollection<ActionLogDto> OverviewActionLogs { get; } = new();
        public System.Collections.ObjectModel.ObservableCollection<DeviceDto> OverviewDevices { get; } = new();
        public System.Collections.ObjectModel.ObservableCollection<DeviceBorrowRecordDto> OverviewDeviceBorrows { get; } = new();
        public System.Collections.ObjectModel.ObservableCollection<MaintenanceScheduleDto> OverviewMaintenanceSchedules { get; } = new();
        public System.Collections.ObjectModel.ObservableCollection<ToolDto> OverviewTools { get; } = new();
        public System.Collections.ObjectModel.ObservableCollection<ChatConversationDto> OverviewChatConversations { get; } = new();

        // ================= CONSTRUCTOR =================
        public DashboardViewModel()
        {
            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
                .AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: false)
                .AddEnvironmentVariables("DESKPILOT_")
                .Build();

            _serverUrl = config["ServerSettings:HubUrl"] ?? "http://localhost:5000/supportHub";
            _apiKey = config["ServerSettings:ApiKey"] ?? string.Empty;
            _apiClient = new AdminApiClient(_serverUrl, _apiKey);
            _hubService = new SupportHubService(_serverUrl, _apiKey);
            AiCopilot = new AiCopilotViewModel(_apiClient);

            DevicesPager = new PagedListState<DeviceDto, DeviceRow>(Devices, (x, cb) => new DeviceRow(x, cb), pageSize: 10);
            ToolsPager = new PagedListState<ToolDto, ToolRow>(Tools, (x, cb) => new ToolRow(x, cb), pageSize: 10);
            MaintenancePager = new PagedListState<MaintenanceScheduleDto, MaintenanceRow>(MaintenanceSchedules, (x, cb) => new MaintenanceRow(x, cb), pageSize: 10);
            DeviceBorrowsPager = new PagedListState<DeviceBorrowRecordDto, BorrowRow>(DeviceBorrows, (x, cb) => new BorrowRow(x, cb), pageSize: 10);
            TicketsPager = new PagedListState<TicketDto, TicketRow>(FilteredTickets, (x, cb) => new TicketRow(x, cb), pageSize: 10, bulkActionLabel: "Hoàn tất đã chọn");
            ActionLogsPager = new PagedListState<ActionLogDto, ActionLogRow>(ActionLogs, (x, cb) => new ActionLogRow(x, cb), pageSize: 10, showBulkAction: false);

            RegisterHubSubscriptions();

            Tickets.CollectionChanged += (_, _) =>
            {
                ApplyTicketFilters();
                NotifySlaMetricsChanged();
            };

            BindTop5(FilteredMachines, OverviewMachines);
            BindTop5(Tickets, OverviewTickets);
            BindTop5(ActionLogs, OverviewActionLogs);
            BindTop5(Devices, OverviewDevices);
            BindTop5(DeviceBorrows, OverviewDeviceBorrows);
            BindTop5(MaintenanceSchedules, OverviewMaintenanceSchedules);
            BindTop5(Tools, OverviewTools);
            BindTop5(ChatConversations, OverviewChatConversations);

            Machines.CollectionChanged += (s, e) =>
            {
                FilterMachines();
                UpdateCounts();
            };
        }

        private static void BindTop5<T>(
            System.Collections.ObjectModel.ObservableCollection<T> source,
            System.Collections.ObjectModel.ObservableCollection<T> target)
        {
            void Sync()
            {
                target.Clear();
                foreach (var item in source.Take(5))
                {
                    target.Add(item);
                }
            }

            source.CollectionChanged += (_, _) => Sync();
            Sync();
        }

        public async Task<(int SuccessCount, int FailCount, string? LastError)> BulkDeleteDevicesAsync()
        {
            var selected = DevicesPager.GetSelectedItems();
            int ok = 0, fail = 0;
            string? lastErr = null;
            foreach (var item in selected)
            {
                var (s, err) = await DeleteDeviceAsync(item.Id);
                if (s) ok++; else { fail++; lastErr = err; }
            }
            DevicesPager.ClearSelection();
            return (ok, fail, lastErr);
        }

        public async Task<(int SuccessCount, int FailCount, string? LastError)> BulkDeleteToolsAsync()
        {
            var selected = ToolsPager.GetSelectedItems();
            int ok = 0, fail = 0;
            string? lastErr = null;
            foreach (var item in selected)
            {
                var (s, err) = await DeleteToolAsync(item.Id);
                if (s) ok++; else { fail++; lastErr = err; }
            }
            ToolsPager.ClearSelection();
            return (ok, fail, lastErr);
        }

        public async Task<(int SuccessCount, int FailCount, string? LastError)> BulkDeleteMaintenanceAsync()
        {
            var selected = MaintenancePager.GetSelectedItems();
            int ok = 0, fail = 0;
            string? lastErr = null;
            foreach (var item in selected)
            {
                var (s, err) = await DeleteMaintenanceScheduleAsync(item.Id);
                if (s) ok++; else { fail++; lastErr = err; }
            }
            MaintenancePager.ClearSelection();
            return (ok, fail, lastErr);
        }

        public async Task<(int SuccessCount, int FailCount, string? LastError)> BulkDeleteDeviceBorrowsAsync()
        {
            var selected = DeviceBorrowsPager.GetSelectedItems();
            int ok = 0, fail = 0;
            string? lastErr = null;
            foreach (var item in selected)
            {
                var (s, err) = await DeleteDeviceBorrowAsync(item.Id);
                if (s) ok++; else { fail++; lastErr = err; }
            }
            DeviceBorrowsPager.ClearSelection();
            return (ok, fail, lastErr);
        }

        public async Task<int> BulkResolveTicketsAsync()
        {
            var selected = TicketsPager.GetSelectedItems();
            int ok = 0;
            foreach (var item in selected)
            {
                await ResolveTicketAsync(item.Id);
                ok++;
            }
            TicketsPager.ClearSelection();
            return ok;
        }

        // ================= SIGNALR REAL-TIME LISTENERS =================
        public Task StartListeningAsync() => IsAuthenticated ? _hubService.StartAsync() : Task.CompletedTask;

        private void RegisterHubSubscriptions()
        {
            _hubService.MachineStatusReceived += status =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var existingMachine = FindMachine(status.MachineName);
                    if (existingMachine != null) ApplyStatus(existingMachine, status);
                    else Machines.Add(status);

                    AppendMetricPoint(status);
                    UpdateCounts();
                    CheckAndAlertResourceThreshold(status);
                });
            };

            _hubService.NewTicketReceived += ticket =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    if (!Tickets.Any(t => t.Id == ticket.Id))
                    {
                        Tickets.Insert(0, ticket);
                    }
                    AddIncident(ticket.MachineName, ticket.UserName, $"[{ticket.PriorityDisplay}/{ticket.CategoryDisplay}] {ticket.Description}", "Sự cố", "#ef4444", "#fdf2f8", "#db2777", ticket.Id);
                    NotificationHelper.Show($"[TICKET {ticket.PriorityDisplay.ToUpperInvariant()}] {ticket.MachineName} ({ticket.UserName})", ticket.Description);
                });
            };

            _hubService.TicketUpdatedReceived += updatedTicket =>
            {
                ApplyUpdatedTicket(updatedTicket);
            };

            _hubService.AlertEventReceived += alertEv =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    AlertEvents.Insert(0, alertEv);
                    if (AlertEvents.Count > 150) AlertEvents.RemoveAt(AlertEvents.Count - 1);

                    var isCrit = string.Equals(alertEv.Severity, TicketPriorityLevels.Critical, StringComparison.OrdinalIgnoreCase);
                    AddIncident(
                        alertEv.MachineName,
                        alertEv.RuleName,
                        alertEv.Title,
                        isCrit ? "Khẩn cấp" : "Cảnh báo",
                        isCrit ? "#dc2626" : "#d97706",
                        isCrit ? "#fee2e2" : "#fffbeb",
                        isCrit ? "#b91c1c" : "#b45309",
                        alertEv.RelatedTicketId);

                    if (isCrit || alertEv.EventType == NotificationEventTypes.SlaBreach || alertEv.EventType == NotificationEventTypes.MachineOffline)
                    {
                        NotificationHelper.Show($"[{alertEv.SeverityDisplay.ToUpperInvariant()}] {alertEv.Title}", alertEv.ActionTaken ?? alertEv.Message);
                    }
                });
            };

            _hubService.TicketResolvedReceived += resolvedTicketId =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var itemToRemove = Tickets.FirstOrDefault(t => t.Id == resolvedTicketId);
                    if (itemToRemove != null)
                    {
                        AddIncident(itemToRemove.MachineName, itemToRemove.UserName, $"Đã xử lý xong: {itemToRemove.Description}", "Hoàn tất", "#10b981", "#dcfce7", "#16a34a");
                        Tickets.Remove(itemToRemove);
                    }
                });
            };

            _hubService.AllTicketsMarkedReadReceived += () =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    Notifications.Clear();
                    OnPropertyChanged(nameof(HasNotifications));
                    OnPropertyChanged(nameof(HasNoNotifications));

                    foreach (var ticket in Tickets)
                    {
                        ticket.IsRead = true;
                    }
                });
            };

            _hubService.MachineWentOfflineReceived += machineName =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var machine = Machines.FirstOrDefault(m =>
                        m.MachineName.Equals(machineName, StringComparison.OrdinalIgnoreCase));
                    if (machine != null)
                    {
                        machine.IsOnline = false;
                        machine.TopProcesses = new List<ProcessInfoDto>();
                        UpdateCounts();
                        AddIncident(machineName, machine.UserName, "Mất kết nối (Offline)", "Mất mạng", "#ef4444", "#fee2e2", "#dc2626");
                    }
                });
            };

            _hubService.CommandFeedbackReceived += (machineName, commandName, isSuccess, message) =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var dotColor = isSuccess ? "#10b981" : "#ef4444";
                    var tagBg = isSuccess ? "#dcfce7" : "#fee2e2";
                    var tagFg = isSuccess ? "#16a34a" : "#dc2626";
                    var tagText = isSuccess ? "Thành công" : "Thất bại";
                    var friendlyCmd = RemoteCommands.GetDisplayName(commandName);

                    AddIncident(machineName, "", $"{friendlyCmd}: {message}", tagText, dotColor, tagBg, tagFg);
                    RaiseCommandFeedback(machineName, commandName, isSuccess, message);

                    var statusText = isSuccess ? "THÀNH CÔNG" : "THẤT BẠI";
                    if (isSuccess)
                    {
                        _ = ModalDialogService.ShowSuccessAsync(
                            "Thực Thi Thành Công",
                            $"Máy trạm: {machineName}\nThao tác: {friendlyCmd}\nKết quả: {statusText}\nChi tiết: {message}");
                    }
                    else
                    {
                        _ = ModalDialogService.ShowWarningAsync(
                            "Kết Quả Thực Thi",
                            $"Máy trạm: {machineName}\nThao tác: {friendlyCmd}\nKết quả: {statusText}\nChi tiết: {message}");
                    }
                });
            };

            _hubService.NewActionLogReceived += newLog =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    ActionLogs.Insert(0, newLog);
                    if (ActionLogs.Count > 50)
                    {
                        ActionLogs.RemoveAt(ActionLogs.Count - 1);
                    }
                });
            };

            _hubService.ChatMessageReceived += chatMsg =>
            {
                Dispatcher.UIThread.Invoke(() => HandleIncomingChatMessage(chatMsg));
            };

            _hubService.TicketRatingReceived += ratedTicket =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var stars = ratedTicket.SatisfactionRating ?? 0;
                    var target = ratedTicket.SatisfactionTargetDisplay;
                    var note = string.IsNullOrWhiteSpace(ratedTicket.SatisfactionComment)
                        ? $"Ticket #{ratedTicket.Id}: {stars}/5 sao ({target})"
                        : $"Ticket #{ratedTicket.Id}: {stars}/5 sao ({target}) — \"{ratedTicket.SatisfactionComment}\"";

                    var isGood = stars >= 4;
                    AddIncident(
                        ratedTicket.MachineName,
                        ratedTicket.UserName,
                        note,
                        $"CSAT {stars}★",
                        isGood ? "#f59e0b" : "#ef4444",
                        isGood ? "#fffbeb" : "#fef2f2",
                        isGood ? "#b45309" : "#dc2626");

                    NotificationHelper.Show(
                        $"[CSAT {stars}★] {ratedTicket.MachineName} ({ratedTicket.UserName})",
                        note);
                });

                _ = LoadCsatSummaryAsync();
            };

            _hubService.ScreenshotResultReceived += screenshotRes =>
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    RaiseScreenshotResult(screenshotRes);

                    if (screenshotRes.Approved && !string.IsNullOrWhiteSpace(screenshotRes.ImageUrl))
                    {
                        AddIncident(
                            screenshotRes.MachineName,
                            screenshotRes.UserName,
                            "Nhân viên đã đồng ý & gửi ảnh chụp màn hình",
                            "Màn hình",
                            "#10b981",
                            "#dcfce7",
                            "#16a34a");

                        ModalDialogService.ShowCustomModal(
                            new DeskPilot.Admin.Avalonia.Views.Dashboard.Dialogs.RemoteScreenshotViewerDialog(this, screenshotRes));
                    }
                    else
                    {
                        var reason = string.IsNullOrWhiteSpace(screenshotRes.Message)
                            ? "Nhân viên đã từ chối yêu cầu chụp màn hình."
                            : screenshotRes.Message;

                        AddIncident(
                            screenshotRes.MachineName,
                            screenshotRes.UserName,
                            reason,
                            "Từ chối",
                            "#f59e0b",
                            "#fffbeb",
                            "#b45309");

                        _ = ModalDialogService.ShowWarningAsync(
                            $"Chụp Màn Hình — {screenshotRes.MachineName}",
                            reason);
                    }
                });
            };

            _hubService.ConnectedOrReconnected += FetchInitialDataAsync;
        }

        private void HandleIncomingChatMessage(ChatMessageDto chatMsg)
        {
            bool isCurrentActive = SelectedConversation != null &&
                SelectedConversation.MachineName.Equals(chatMsg.MachineName, StringComparison.OrdinalIgnoreCase);

            if (isCurrentActive)
            {
                CurrentChatMessages.Add(chatMsg);
            }

            var displayMsg = !string.IsNullOrWhiteSpace(chatMsg.Message)
                ? chatMsg.Message
                : (!string.IsNullOrEmpty(chatMsg.ImageUrl) ? "[Hình ảnh]" : string.Empty);

            var existingConv = ChatConversations.FirstOrDefault(c =>
                c.MachineName.Equals(chatMsg.MachineName, StringComparison.OrdinalIgnoreCase));

            if (existingConv != null)
            {
                existingConv.LastMessage = displayMsg;
                existingConv.LastMessageAt = chatMsg.SentAt;
                if (!chatMsg.IsFromAdmin) existingConv.UserName = chatMsg.SenderName;

                if (!chatMsg.IsFromAdmin && !isCurrentActive)
                    existingConv.UnreadCount++;
                else if (isCurrentActive)
                    existingConv.UnreadCount = 0;

                ChatConversations.Remove(existingConv);
                ChatConversations.Insert(0, existingConv);
            }
            else
            {
                var isOnline = FindMachine(chatMsg.MachineName)?.IsOnline ?? false;
                ChatConversations.Insert(0, new ChatConversationDto
                {
                    MachineName = chatMsg.MachineName,
                    UserName = !chatMsg.IsFromAdmin ? chatMsg.SenderName : "",
                    LastMessage = displayMsg,
                    LastMessageAt = chatMsg.SentAt,
                    IsOnline = isOnline,
                    UnreadCount = (!chatMsg.IsFromAdmin && !isCurrentActive) ? 1 : 0
                });
            }

            if (!chatMsg.IsFromAdmin)
            {
                AddIncident(chatMsg.MachineName, chatMsg.SenderName, $"Chat: {displayMsg}", "Tin nhắn", "#3b82f6", "#eff6ff", "#2563eb");
                NotificationHelper.Show($"[CHAT] Từ {chatMsg.MachineName} ({chatMsg.SenderName})", displayMsg);
            }
        }

        private async Task FetchInitialDataAsync()
        {
            try
            {
                if (!_hubService.IsConnected) return;

                var machines = await _hubService.GetMachinesAsync();
                var oldTickets = await _hubService.GetActiveTicketsAsync();

                Dispatcher.UIThread.Invoke(() =>
                {
                    foreach (var m in machines)
                    {
                        var existing = FindMachine(m.MachineName);
                        if (existing != null) ApplyStatus(existing, m);
                        else Machines.Add(m);
                    }
                    UpdateCounts();

                    Tickets.Clear();
                    if (oldTickets != null)
                    {
                        foreach (var ticket in oldTickets)
                        {
                            Tickets.Add(ticket);
                        }

                        // Seed danh sách thông báo từ các ticket chưa đọc (mới nhất lên đầu)
                        foreach (var ticket in oldTickets.Where(t => !t.IsRead).OrderBy(t => t.CreatedAt))
                        {
                            AddNotification(
                                ticket.MachineName,
                                ticket.UserName,
                                ticket.Description,
                                "Ticket",
                                "#ef4444",
                                "#fdf2f8",
                                "#db2777",
                                ticket.CreatedAt.ToString("HH:mm"),
                                ticket.Id);
                        }
                    }
                });

                await Task.WhenAll(
                    LoadActionLogsAsync(),
                    LoadCsatSummaryAsync(),
                    LoadChatConversationsAsync(),
                    LoadDevicesAsync(),
                    LoadToolsAsync(),
                    LoadMaintenanceSchedulesAsync(),
                    LoadDeviceBorrowsAsync(),
                    LoadKnowledgeArticlesAsync(),
                    LoadAlertsSlaDataAsync());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SignalR Error] Lỗi kết nối hoặc tải dữ liệu: {ex.Message}");
            }
        }

        public Task RefreshOverviewAsync() => FetchInitialDataAsync();
    }
}
