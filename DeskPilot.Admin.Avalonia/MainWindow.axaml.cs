using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Admin.Avalonia.Views;

namespace DeskPilot.Admin.Avalonia;

public partial class MainWindow : Window
{
    public DashboardViewModel ViewModel { get; } = new();

    // Cache các View để chuyển tab tức thì và giữ nguyên trạng thái cuộn
    private ChatView? _chatView;
    private DashboardView? _dashboardView;
    private TicketsView? _ticketsView;
    private ActionLogsView? _actionLogsView;
    private DevicesView? _devicesView;
    private ToolsView? _toolsView;
    private MaintenanceView? _maintenanceView;
    private DeviceBorrowView? _deviceBorrowView;
    private KnowledgeBaseView? _knowledgeView;
    private UsersRolesView? _usersRolesView;
    private AlertsSlaView? _alertsSlaView;

    private TaskCompletionSource<bool>? _modalTcs;
    private readonly DispatcherTimer _notifCloseTimer;
    private bool _isSidebarCollapsed;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = ViewModel;

        _notifCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _notifCloseTimer.Tick += (_, _) =>
        {
            _notifCloseTimer.Stop();
            NotificationPopup.IsOpen = false;
        };

        // Đăng ký Modal Dialog Service toàn hệ thống
        ModalDialogService.Register(this);

        // Khởi tạo các View dùng chung trong SPA
        _chatView = new ChatView { DataContext = ViewModel };
        _dashboardView = new DashboardView { DataContext = ViewModel };
        _ticketsView = new TicketsView { DataContext = ViewModel };
        _actionLogsView = new ActionLogsView { DataContext = ViewModel };
        _devicesView = new DevicesView { DataContext = ViewModel };
        _deviceBorrowView = new DeviceBorrowView { DataContext = ViewModel };
        _toolsView = new ToolsView { DataContext = ViewModel };
        _maintenanceView = new MaintenanceView { DataContext = ViewModel };
        _knowledgeView = new KnowledgeBaseView { DataContext = ViewModel };
        _usersRolesView = new UsersRolesView { DataContext = ViewModel };
        _alertsSlaView = new AlertsSlaView { DataContext = ViewModel };

        // Mặc định hiển thị tab Trò chuyện khi vô lần đầu tiên
        ViewModel.CurrentView = _chatView;
        ViewModel.CurrentTab = "Chat";
        UpdateTopBarTitle("Chat");

        Loaded += async (s, e) =>
        {
            await ViewModel.StartListeningAsync();
        };
    }

    private void UpdateTopBarTitle(string tabKey)
    {
        TopBarTitle.Text = tabKey switch
        {
            "Dashboard"    => "Tổng quan hệ thống",
            "Chat"         => "Trò chuyện trực tuyến",
            "Tickets"      => "Danh sách Ticket",
            "Logs"         => "Nhật ký thao tác",
            "Devices"      => "Quản lý Thiết bị",
            "DeviceBorrow" => "Mượn Trả Thiết Bị",
            "Tools"        => "Quản lý Công cụ",
            "Maintenance"  => "Lịch Bảo Trì",
            "Knowledge"    => "Kho Kiến thức IT",
            "Rbac"         => "Tài khoản & Vai trò",
            "AlertsSla"    => "Cảnh báo chủ động & SLA",
            _              => "DeskPilot"
        };
    }

    private void BtnToggleSidebar_Click(object? sender, RoutedEventArgs e)
    {
        _isSidebarCollapsed = !_isSidebarCollapsed;
        bool expanded = !_isSidebarCollapsed;

        RootShellGrid.ColumnDefinitions[0].Width = new GridLength(expanded ? 252 : 76);
        SidebarCollapseGlyph.Text = expanded ? "«" : "»";

        BrandTextPanel.IsVisible = expanded;
        NavGroupMain.IsVisible = expanded;
        NavGroupManage.IsVisible = expanded;
        NavDepartmentsSection.IsVisible = expanded;
        SidebarBottomCard.IsVisible = expanded;

        NavLabelOverview.IsVisible = expanded;
        NavLabelChat.IsVisible = expanded;
        NavLabelTickets.IsVisible = expanded;
        NavLabelLogs.IsVisible = expanded;
        NavLabelAlertsSla.IsVisible = expanded;
        NavLabelDevices.IsVisible = expanded;
        NavLabelBorrow.IsVisible = expanded;
        NavLabelTools.IsVisible = expanded;
        NavLabelMaintenance.IsVisible = expanded;
        NavLabelKnowledge.IsVisible = expanded;
        NavLabelRbac.IsVisible = expanded;
        NavLabelSettings.IsVisible = expanded;

        NavBadgeChat.IsVisible = expanded;
        NavBadgeTickets.IsVisible = expanded;
        NavBadgeBorrow.IsVisible = expanded;
        NavBadgeKnowledge.IsVisible = expanded;
        NavBadgeRbac.IsVisible = expanded;
        if (!expanded) NavBadgeAlertsSla.IsVisible = false;
        else NavBadgeAlertsSla.IsVisible = ViewModel.HasSlaBreached;
    }

    // Điều hướng sang Tab Trò chuyện
    public void NavigateToChat()
    {
        _chatView ??= new ChatView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Chat";
        ViewModel.CurrentView = _chatView;
        UpdateTopBarTitle("Chat");
    }

    // Điều hướng sang Tab Tổng quan (Dàn máy + Live Feed)
    public void NavigateToOverview()
    {
        _dashboardView ??= new DashboardView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Dashboard";
        ViewModel.CurrentView = _dashboardView;
        UpdateTopBarTitle("Dashboard");
    }

    // Điều hướng sang Tab Danh sách Ticket
    public void NavigateToTickets()
    {
        _ticketsView ??= new TicketsView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Tickets";
        ViewModel.CurrentView = _ticketsView;
        UpdateTopBarTitle("Tickets");
    }

    // Điều hướng sang Tab Quản lý Runbook / Action Logs
    public void NavigateToLogs()
    {
        _actionLogsView ??= new ActionLogsView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Logs";
        ViewModel.CurrentView = _actionLogsView;
        UpdateTopBarTitle("Logs");
    }

    // Điều hướng sang Tab Quản lý Thiết bị
    public void NavigateToDevices()
    {
        _devicesView ??= new DevicesView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Devices";
        ViewModel.CurrentView = _devicesView;
        UpdateTopBarTitle("Devices");
    }

    // Điều hướng sang Tab Mượn Trả Thiết Bị
    public void NavigateToDeviceBorrow()
    {
        _deviceBorrowView ??= new DeviceBorrowView { DataContext = ViewModel };
        ViewModel.CurrentTab = "DeviceBorrow";
        ViewModel.CurrentView = _deviceBorrowView;
        UpdateTopBarTitle("DeviceBorrow");
    }

    // Điều hướng sang Tab Quản lý Công cụ
    public void NavigateToTools()
    {
        _toolsView ??= new ToolsView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Tools";
        ViewModel.CurrentView = _toolsView;
        UpdateTopBarTitle("Tools");
    }

    // Điều hướng sang Tab Kế hoạch Bảo trì
    public void NavigateToMaintenance()
    {
        _maintenanceView ??= new MaintenanceView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Maintenance";
        ViewModel.CurrentView = _maintenanceView;
        UpdateTopBarTitle("Maintenance");
    }

    // Điều hướng sang Tab Kho Kiến thức IT (Hybrid RAG)
    public void NavigateToKnowledge()
    {
        _knowledgeView ??= new KnowledgeBaseView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Knowledge";
        ViewModel.CurrentView = _knowledgeView;
        UpdateTopBarTitle("Knowledge");
    }

    // Điều hướng sang Tab Tài khoản & Vai trò (RBAC)
    public void NavigateToRbac()
    {
        if (!ViewModel.CanAccessRbacTab) return;
        _usersRolesView ??= new UsersRolesView { DataContext = ViewModel };
        ViewModel.CurrentTab = "Rbac";
        ViewModel.CurrentView = _usersRolesView;
        UpdateTopBarTitle("Rbac");
    }

    // Điều hướng sang Tab Cảnh báo chủ động & SLA
    public void NavigateToAlertsSla()
    {
        _alertsSlaView ??= new AlertsSlaView { DataContext = ViewModel };
        ViewModel.CurrentTab = "AlertsSla";
        ViewModel.CurrentView = _alertsSlaView;
        UpdateTopBarTitle("AlertsSla");
    }

    private void NavChat_Click(object? sender, RoutedEventArgs e) => NavigateToChat();
    private void NavOverview_Click(object? sender, RoutedEventArgs e) => NavigateToOverview();
    private void NavTickets_Click(object? sender, RoutedEventArgs e) => NavigateToTickets();
    private void NavLogs_Click(object? sender, RoutedEventArgs e) => NavigateToLogs();
    private void NavAlertsSla_Click(object? sender, RoutedEventArgs e) => NavigateToAlertsSla();
    private void NavDevices_Click(object? sender, RoutedEventArgs e) => NavigateToDevices();
    private void NavDeviceBorrow_Click(object? sender, RoutedEventArgs e) => NavigateToDeviceBorrow();
    private void NavTools_Click(object? sender, RoutedEventArgs e) => NavigateToTools();
    private void NavMaintenance_Click(object? sender, RoutedEventArgs e) => NavigateToMaintenance();
    private void NavKnowledge_Click(object? sender, RoutedEventArgs e) => NavigateToKnowledge();
    private void NavRbac_Click(object? sender, RoutedEventArgs e) => NavigateToRbac();

    private async void BtnLoginSubmit_Click(object? sender, RoutedEventArgs e) => await PerformLoginAsync();

    private async void LoginInput_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await PerformLoginAsync();
        }
    }

    private async Task PerformLoginAsync()
    {
        LoginErrorText.IsVisible = false;
        BtnLoginSubmit.IsEnabled = false;
        BtnLoginSubmit.Content = "Đang đăng nhập...";
        try
        {
            var (ok, err) = await ViewModel.LoginAsync(LoginUsernameBox.Text ?? "", LoginPasswordBox.Text ?? "");
            if (ok)
            {
                LoginPasswordBox.Text = string.Empty;
                NavigateToOverview();
            }
            else
            {
                LoginErrorText.Text = err ?? "Đăng nhập thất bại.";
                LoginErrorText.IsVisible = true;
            }
        }
        finally
        {
            BtnLoginSubmit.IsEnabled = true;
            BtnLoginSubmit.Content = "Đăng nhập";
        }
    }

    private async void BtnLogout_Click(object? sender, RoutedEventArgs e)
    {
        var ok = await ModalDialogService.ShowConfirmAsync("Đăng xuất", "Bạn có chắc chắn muốn đăng xuất khỏi DeskPilot Admin?");
        if (!ok) return;
        await ViewModel.LogoutAsync();
    }

    private async void NavSettings_Click(object? sender, RoutedEventArgs e)
    {
        await ModalDialogService.ShowInfoAsync(
            "Cài Đặt Hệ Thống",
            "DeskPilot IT Command Center (Avalonia Edition)\nHệ thống giám sát và điều khiển máy trạm đa nền tảng.\nPhát triển bởi đội ngũ kỹ thuật IT.");
    }

    // Lọc theo phòng ban trên Sidebar
    private void DeptButton_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string deptName)
        {
            ViewModel.SelectedDepartment = deptName;
            if (ViewModel.CurrentTab != "Dashboard")
            {
                NavigateToOverview();
            }
        }
    }

    #region IN-APP MODAL OVERLAY LOGIC
    public Task<bool> ShowModalAsync(string title, string message, ModalType type, string confirmText, string cancelText)
    {
        _modalTcs?.TrySetResult(false);
        _modalTcs = new TaskCompletionSource<bool>();

        ModalTitle.Text = title;
        ModalMessage.Text = message;
        ModalBtnConfirm.Content = confirmText;
        ModalBtnCancel.Content = cancelText;

        switch (type)
        {
            case ModalType.Success:
                ModalIconBg.Background = Brush.Parse("#E6F8EF");
                ModalIconPath.Foreground = Brush.Parse("#16A36A");
                ModalIconPath.Data = Geometry.Parse("M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z");
                ModalBtnConfirm.Background = Brush.Parse("#16A36A");
                ModalBtnCancel.IsVisible = false;
                ModalBtnConfirm.Width = 200;
                break;

            case ModalType.Warning:
                ModalIconBg.Background = Brush.Parse("#FEF4E5");
                ModalIconPath.Foreground = Brush.Parse("#F5A623");
                ModalIconPath.Data = Geometry.Parse("M1 21h22L12 2 1 21zm12-3h-2v-2h2v2zm0-4h-2v-4h2v4z");
                ModalBtnConfirm.Background = Brush.Parse("#F5A623");
                ModalBtnCancel.IsVisible = false;
                ModalBtnConfirm.Width = 200;
                break;

            case ModalType.Error:
                ModalIconBg.Background = Brush.Parse("#FDE8E9");
                ModalIconPath.Foreground = Brush.Parse("#E85D68");
                ModalIconPath.Data = Geometry.Parse("M12 2C6.47 2 2 6.47 2 12s4.47 10 10 10 10-4.47 10-10S17.53 2 12 2zm5 13.59L15.59 17 12 13.41 8.41 17 7 15.59 10.59 12 7 8.41 8.41 7 12 10.59 15.59 7 17 8.41 13.41 12 17 15.59z");
                ModalBtnConfirm.Background = Brush.Parse("#E85D68");
                ModalBtnCancel.IsVisible = false;
                ModalBtnConfirm.Width = 200;
                break;

            case ModalType.Confirm:
                ModalIconBg.Background = Brush.Parse("#EAF2FF");
                ModalIconPath.Foreground = Brush.Parse("#4285F4");
                ModalIconPath.Data = Geometry.Parse("M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 16h-2v-2h2v2zm1.07-7.75l-.9.92C12.45 11.9 12 12.5 12 14h-2v-.5c0-1.1.45-2.1 1.17-2.83l1.24-1.26c.37-.36.59-.86.59-1.41 0-1.1-.9-2-2-2s-2 .9-2 2H7c0-2.76 2.24-5 5-5s5 2.24 5 5c0 1.04-.42 1.99-1.07 2.75z");
                ModalBtnConfirm.Background = Brush.Parse("#4285F4");
                ModalBtnCancel.IsVisible = true;
                ModalBtnCancel.Width = 130;
                ModalBtnConfirm.Width = 130;
                break;

            default: // Info
                ModalIconBg.Background = Brush.Parse("#EAF2FF");
                ModalIconPath.Foreground = Brush.Parse("#4285F4");
                ModalIconPath.Data = Geometry.Parse("M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm1 15h-2v-6h2v6zm0-8h-2V7h2v2z");
                ModalBtnConfirm.Background = Brush.Parse("#4285F4");
                ModalBtnCancel.IsVisible = false;
                ModalBtnConfirm.Width = 200;
                break;
        }

        ModalBackdrop.IsVisible = true;
        return _modalTcs.Task;
    }

    private void ModalBtnConfirm_Click(object? sender, RoutedEventArgs e)
    {
        ModalBackdrop.IsVisible = false;
        _modalTcs?.TrySetResult(true);
    }

    private void ModalBtnCancel_Click(object? sender, RoutedEventArgs e)
    {
        ModalBackdrop.IsVisible = false;
        _modalTcs?.TrySetResult(false);
    }

    private Control? _currentCustomModal;
    private Panel? _customModalOriginalParent;

    public void ShowCustomModal(Control content)
    {
        if (content.Parent is Panel parent)
        {
            _customModalOriginalParent = parent;
            parent.Children.Remove(content);
        }

        _currentCustomModal = content;
        content.IsVisible = true;
        ViewModalContainer.Content = content;
        ViewModalOverlay.IsVisible = true;
    }

    public void CloseCustomModal()
    {
        ViewModalOverlay.IsVisible = false;
        ViewModalContainer.Content = null;

        if (_currentCustomModal != null)
        {
            _currentCustomModal.IsVisible = false;
            if (_customModalOriginalParent != null && !_customModalOriginalParent.Children.Contains(_currentCustomModal))
            {
                _customModalOriginalParent.Children.Add(_currentCustomModal);
            }
            _currentCustomModal = null;
            _customModalOriginalParent = null;
        }
    }
    #endregion

    private void BtnToggleAiCopilot_Click(object? sender, RoutedEventArgs e)
    {
        ViewModel.AiCopilot.Toggle();
    }

    private void NotificationBell_PointerEntered(object? sender, PointerEventArgs e)
    {
        _notifCloseTimer.Stop();
        NotificationPopup.IsOpen = true;
    }

    private void NotificationBell_PointerExited(object? sender, PointerEventArgs e)
    {
        _notifCloseTimer.Start();
    }

    private void NotificationPopup_PointerEntered(object? sender, PointerEventArgs e)
    {
        _notifCloseTimer.Stop();
    }

    private void NotificationPopup_PointerExited(object? sender, PointerEventArgs e)
    {
        _notifCloseTimer.Start();
    }

    private void BtnMarkAllNotificationsRead_Click(object? sender, RoutedEventArgs e)
    {
        ViewModel.MarkAllNotificationsAsRead();
    }
}
