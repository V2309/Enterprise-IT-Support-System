using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DeskPilot.Client.Helpers;
using DeskPilot.Client.Models;
using DeskPilot.Client.Services;
using DeskPilot.Client.ViewModels;
using DeskPilot.Client.Views;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Client
{
    public partial class MainWindow : Window
    {
        private static readonly SolidColorBrush ConnectedBrush = CreateFrozenBrush(16, 185, 129);
        private static readonly SolidColorBrush ErrorBrush = CreateFrozenBrush(239, 68, 68);
        private static readonly SolidColorBrush ConnectingBrush = CreateFrozenBrush(245, 158, 11);

        private readonly ClientSettings _settings;
        private readonly HardwareMonitorService _monitorService = new();
        private readonly RunbookExecutor _runbookExecutor = new();
        private readonly SignalRClientService _signalRService;
        private readonly ChatMediaUploadService _mediaUploadService;
        private readonly ChatViewModel _chatViewModel;
        private readonly DashboardViewModel _dashboardViewModel;
        private readonly TrayIconService _trayService;
        private bool _isExplicitExit;

        public MainWindow()
        {
            InitializeComponent();
            PositionCenterScreen();

            _settings = ClientSettings.Load();
            _signalRService = new SignalRClientService(_settings, _runbookExecutor);
            _mediaUploadService = new ChatMediaUploadService(_settings);
            _chatViewModel = new ChatViewModel(_signalRService, _mediaUploadService, _runbookExecutor);
            _dashboardViewModel = new DashboardViewModel(_monitorService, _signalRService, _runbookExecutor, _settings);
            _trayService = new TrayIconService(MyNotifyIcon);

            DashboardView.DataContext = _dashboardViewModel;
            ChatOverlay.DataContext = _chatViewModel;

            TxtMachineName.Text = _dashboardViewModel.MachineName;
            TxtUserName.Text = _dashboardViewModel.UserName;

            _signalRService.OnRemoteCommandExecuted += OnRemoteCommandExecuted;
            _signalRService.OnChatMessageReceived += OnChatMessageReceived;
            _signalRService.OnTicketClosedForRating += OnTicketClosedForRating;
            _signalRService.OnScreenshotConsentRequested += OnScreenshotConsentRequested;
            _signalRService.OnStatusChanged += OnConnectionStatusChanged;

            Loaded += async (_, _) => await _signalRService.StartConnectionAsync();
            _dashboardViewModel.Start();
        }

        private void OnConnectionStatusChanged(string status)
        {
            Dispatcher.InvokeAsync(async () =>
            {
                TxtConnectionStatus.Text = status;
                if (status == AppConstants.ConnectedStatusText)
                {
                    DotConnectionStatus.Fill = ConnectedBrush;
                    if (ChatOverlay.Visibility == Visibility.Visible)
                    {
                        await _chatViewModel.LoadHistoryIfNeededAsync();
                    }
                }
                else if (status.Contains("Lỗi", StringComparison.OrdinalIgnoreCase) || status.Contains("Mất", StringComparison.OrdinalIgnoreCase))
                {
                    DotConnectionStatus.Fill = ErrorBrush;
                }
                else
                {
                    DotConnectionStatus.Fill = ConnectingBrush;
                }
            });
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void SettingsButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBox.Show(
                "DeskPilot Client v1.0\nHệ thống hỗ trợ kỹ thuật và tự chẩn đoán máy trạm.",
                "Cài đặt & Giới thiệu",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private void BtnBorrowDevice_Click(object sender, RoutedEventArgs e)
        {
            _dashboardViewModel.OpenBorrowPortal();
        }

        private void OnRemoteCommandExecuted(string commandName, CommandResult result)
        {
            Dispatcher.BeginInvoke(() => _trayService.ShowRemoteCommandResult(result));
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Hide();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isExplicitExit)
            {
                e.Cancel = true;
                Hide();
            }
        }

        private void MyNotifyIcon_TrayMouseDoubleClick(object sender, RoutedEventArgs e) => ShowAppWindow();

        private void MenuOpen_Click(object sender, RoutedEventArgs e) => ShowAppWindow();

        private void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            _isExplicitExit = true;
            _dashboardViewModel.Stop();
            _trayService.Dispose();
            Application.Current.Shutdown();
        }

        private void ShowAppWindow()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private async void BtnToggleChat_Click(object sender, RoutedEventArgs e)
        {
            if (ChatOverlay.Visibility == Visibility.Visible)
            {
                CloseChatView();
            }
            else
            {
                await OpenChatViewAsync();
            }
        }

        private void ChatOverlay_BackRequested(object? sender, EventArgs e) => CloseChatView();

        private async Task OpenChatViewAsync()
        {
            DashboardView.Visibility = Visibility.Collapsed;
            ChatOverlay.Visibility = Visibility.Visible;
            BadgeNewMessage.Visibility = Visibility.Collapsed;
            ChatOverlay.FocusInput();

            await _chatViewModel.LoadHistoryIfNeededAsync();
        }

        private void CloseChatView()
        {
            ChatOverlay.Visibility = Visibility.Collapsed;
            DashboardView.Visibility = Visibility.Visible;
        }

        private void OnChatMessageReceived(ChatMessageDto msg)
        {
            Dispatcher.BeginInvoke(() =>
            {
                _chatViewModel.HandleIncomingMessage(msg);

                if (ChatOverlay.Visibility != Visibility.Visible)
                {
                    BadgeNewMessage.Visibility = Visibility.Visible;
                    if (msg.IsFromAdmin)
                    {
                        _trayService.ShowIncomingChatNotification(msg);
                    }
                }
                else
                {
                    ChatOverlay.ScrollToEnd();
                }
            });
        }

        private void OnTicketClosedForRating(TicketClosedNotificationDto notice)
        {
            Dispatcher.BeginInvoke(async () =>
            {
                var ratingWin = new CsatRatingWindow(notice);
                ratingWin.ShowDialog();

                if (!ratingWin.Submitted) return;

                try
                {
                    await _signalRService.SubmitTicketRatingAsync(
                        notice.TicketId,
                        ratingWin.SelectedRating,
                        ratingWin.Comment,
                        ratingWin.SelectedTarget);

                    _trayService.ShowInfoNotification(
                        "Cảm ơn bạn đã đánh giá!",
                        $"Đã gửi đánh giá {ratingWin.SelectedRating}/5 sao cho Ticket #{notice.TicketId}.");
                }
                catch (Exception ex)
                {
                    _trayService.ShowInfoNotification(
                        "Không gửi được đánh giá",
                        ex.Message,
                        isWarning: true);
                }
            });
        }

        private void OnScreenshotConsentRequested(RemoteScreenshotRequestDto request)
        {
            Dispatcher.BeginInvoke(async () =>
            {
                var consentWin = new ScreenshotConsentWindow(request);
                consentWin.ShowDialog();

                if (!consentWin.IsApproved)
                {
                    var reasonMsg = consentWin.TimedOut
                        ? "Hết thời gian chờ phản hồi (60 giây), yêu cầu tự động từ chối."
                        : "Nhân viên đã từ chối yêu cầu chụp màn hình.";

                    await _signalRService.ReportScreenshotResultAsync(new RemoteScreenshotResponseDto
                    {
                        RequestId = request.RequestId,
                        MachineName = Environment.MachineName,
                        UserName = Environment.UserName,
                        Approved = false,
                        Message = reasonMsg
                    });
                    return;
                }

                try
                {
                    // Đợi hộp thoại đóng hoàn toàn để không che nội dung màn hình cần chụp
                    await Task.Delay(250);

                    var pngBytes = ScreenCaptureService.CaptureScreenPngBytes();
                    await using var ms = new MemoryStream(pngBytes);
                    var fileName = $"screenshot_{Environment.MachineName}_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                    var imageUrl = await _mediaUploadService.UploadScreenshotStreamAsync(ms, fileName);

                    await _signalRService.ReportScreenshotResultAsync(new RemoteScreenshotResponseDto
                    {
                        RequestId = request.RequestId,
                        MachineName = Environment.MachineName,
                        UserName = Environment.UserName,
                        Approved = true,
                        ImageUrl = imageUrl,
                        Message = "Nhân viên đã đồng ý và gửi ảnh chụp màn hình thành công."
                    });

                    _trayService.ShowInfoNotification(
                        "Đã gửi ảnh chụp màn hình",
                        $"Ảnh màn hình đã được gửi tới {request.RequestedBy} để hỗ trợ kiểm tra lỗi.");
                }
                catch (Exception ex)
                {
                    await _signalRService.ReportScreenshotResultAsync(new RemoteScreenshotResponseDto
                    {
                        RequestId = request.RequestId,
                        MachineName = Environment.MachineName,
                        UserName = Environment.UserName,
                        Approved = false,
                        Message = $"Nhân viên đã đồng ý nhưng chụp/tải ảnh thất bại: {ex.Message}"
                    });

                    _trayService.ShowInfoNotification(
                        "Lỗi gửi ảnh chụp màn hình",
                        ex.Message,
                        isWarning: true);
                }
            });
        }

        private void PositionCenterScreen()
        {
            var workingArea = SystemParameters.WorkArea;
            Left = workingArea.Left + (workingArea.Width - Width) / 2;
            Top = workingArea.Top + (workingArea.Height - Height) / 2;
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
