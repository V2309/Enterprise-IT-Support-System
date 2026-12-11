using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Client.Views
{
    public partial class CsatRatingWindow : Window
    {
        private static readonly SolidColorBrush ActiveStarBrush = new(Color.FromRgb(245, 158, 11));   // Amber 500
        private static readonly SolidColorBrush InactiveStarBrush = new(Color.FromRgb(203, 213, 225)); // Slate 300

        private readonly Button[] _starButtons;

        public int SelectedRating { get; private set; }
        public string SelectedTarget => RadTargetAi.IsChecked == true
            ? "AI"
            : (RadTargetBoth.IsChecked == true ? "Both" : "IT");
        public string? Comment => string.IsNullOrWhiteSpace(TxtComment.Text) ? null : TxtComment.Text.Trim();
        public bool Submitted { get; private set; }

        public CsatRatingWindow(TicketClosedNotificationDto notice)
        {
            InitializeComponent();
            _starButtons = new[] { Star1, Star2, Star3, Star4, Star5 };

            TxtTicketMeta.Text = $"Ticket #{notice.TicketId} • Xử lý bởi {notice.ResolvedByName}";
            TxtDescription.Text = string.IsNullOrWhiteSpace(notice.Description)
                ? "Sự cố đã được xử lý hoàn tất."
                : notice.Description;
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void Star_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out var rating))
            {
                SelectedRating = rating;
                RenderStars(SelectedRating);
                BtnSubmit.IsEnabled = true;
            }
        }

        private void Star_MouseEnter(object sender, MouseEventArgs e)
        {
            if (sender is Button btn && int.TryParse(btn.Tag?.ToString(), out var hoverRating))
            {
                RenderStars(hoverRating);
            }
        }

        private void Star_MouseLeave(object sender, MouseEventArgs e)
        {
            RenderStars(SelectedRating);
        }

        private void RenderStars(int count)
        {
            for (int i = 0; i < _starButtons.Length; i++)
            {
                if (_starButtons[i].Content is TextBlock tb)
                {
                    tb.Foreground = (i < count) ? ActiveStarBrush : InactiveStarBrush;
                }
            }

            TxtRatingLabel.Text = count switch
            {
                1 => "1 sao — Rất không hài lòng",
                2 => "2 sao — Chưa hài lòng",
                3 => "3 sao — Bình thường",
                4 => "4 sao — Hài lòng",
                5 => "5 sao — Rất hài lòng!",
                _ => "Chọn từ 1 đến 5 sao"
            };
        }

        private void BtnSubmit_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedRating < 1 || SelectedRating > 5) return;
            Submitted = true;
            Close();
        }

        private void BtnSkip_Click(object sender, RoutedEventArgs e)
        {
            Submitted = false;
            Close();
        }
    }
}
