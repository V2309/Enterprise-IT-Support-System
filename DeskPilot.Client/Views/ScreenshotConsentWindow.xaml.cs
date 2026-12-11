using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Client.Views
{
    public partial class ScreenshotConsentWindow : Window
    {
        private readonly DispatcherTimer _countdownTimer;
        private int _secondsRemaining = 60;

        public bool IsApproved { get; private set; }
        public bool TimedOut { get; private set; }

        public ScreenshotConsentWindow(RemoteScreenshotRequestDto request)
        {
            InitializeComponent();

            TxtRequester.Text = $"Yêu cầu bởi: {request.RequestedBy}";
            TxtReason.Text = string.IsNullOrWhiteSpace(request.Reason)
                ? "Hỗ trợ kiểm tra lỗi hiển thị trên màn hình."
                : request.Reason;

            _countdownTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _countdownTimer.Tick += (_, _) =>
            {
                _secondsRemaining--;
                if (_secondsRemaining <= 0)
                {
                    _countdownTimer.Stop();
                    IsApproved = false;
                    TimedOut = true;
                    Close();
                }
                else
                {
                    TxtCountdown.Text = $"Tự từ chối sau {_secondsRemaining}s";
                }
            };

            Loaded += (_, _) => _countdownTimer.Start();
            Closed += (_, _) => _countdownTimer.Stop();
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void BtnApprove_Click(object sender, RoutedEventArgs e)
        {
            IsApproved = true;
            TimedOut = false;
            Close();
        }

        private void BtnDeny_Click(object sender, RoutedEventArgs e)
        {
            IsApproved = false;
            TimedOut = false;
            Close();
        }
    }
}
