using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        public ObservableCollection<TicketDto> Tickets { get; set; } = new();
        public ObservableCollection<TicketDto> FilteredTickets { get; } = new();
        public ObservableCollection<TicketDto> RecentRatedTickets { get; } = new();
        public ObservableCollection<IncidentFeedItem> LiveIncidents { get; set; } = new();
        public ObservableCollection<IncidentFeedItem> Notifications { get; } = new();

        private string _ticketPriorityFilter = "All";
        public string TicketPriorityFilter
        {
            get => _ticketPriorityFilter;
            set { if (_ticketPriorityFilter != value) { _ticketPriorityFilter = value; OnPropertyChanged(); ApplyTicketFilters(); } }
        }

        private string _ticketCategoryFilter = "All";
        public string TicketCategoryFilter
        {
            get => _ticketCategoryFilter;
            set { if (_ticketCategoryFilter != value) { _ticketCategoryFilter = value; OnPropertyChanged(); ApplyTicketFilters(); } }
        }

        private string _ticketSlaFilter = "All";
        public string TicketSlaFilter
        {
            get => _ticketSlaFilter;
            set { if (_ticketSlaFilter != value) { _ticketSlaFilter = value; OnPropertyChanged(); ApplyTicketFilters(); } }
        }

        public void ApplyTicketFilters()
        {
            var filtered = Tickets.Where(t =>
            {
                if (_ticketPriorityFilter != "All" && !string.Equals(t.Priority, _ticketPriorityFilter, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (_ticketCategoryFilter != "All" && !string.Equals(t.Category, _ticketCategoryFilter, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (_ticketSlaFilter == "Breached" && !t.IsSlaBreached) return false;
                if (_ticketSlaFilter == "Warning" && !t.IsSlaWarning) return false;
                if (_ticketSlaFilter == "Escalated" && !t.IsEscalated) return false;
                return true;
            }).ToList();

            FilteredTickets.Clear();
            foreach (var item in filtered)
            {
                FilteredTickets.Add(item);
            }
        }

        private CsatSummaryDto? _csatSummary;
        public CsatSummaryDto? CsatSummary
        {
            get => _csatSummary;
            private set
            {
                _csatSummary = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CsatAverageDisplay));
                OnPropertyChanged(nameof(CsatBreakdownDisplay));
                OnPropertyChanged(nameof(CsatRatedCount));
                OnPropertyChanged(nameof(HasCsatRatings));
            }
        }

        public int CsatRatedCount => CsatSummary?.TotalRatedTickets ?? 0;
        public bool HasCsatRatings => RecentRatedTickets.Count > 0;
        public string CsatAverageDisplay => CsatSummary?.AverageRating.HasValue == true
            ? $"★ {CsatSummary.AverageRating:0.0} / 5"
            : "★ Chưa có";
        public string CsatBreakdownDisplay
        {
            get
            {
                if (CsatSummary == null || CsatSummary.TotalRatedTickets == 0)
                    return "Chưa có đánh giá CSAT trong 30 ngày";
                var itPart = CsatSummary.ItAverageRating.HasValue ? $"IT: {CsatSummary.ItAverageRating:0.0}★ ({CsatSummary.ItRatedCount})" : "IT: —";
                var aiPart = CsatSummary.AiAverageRating.HasValue ? $"AI: {CsatSummary.AiAverageRating:0.0}★ ({CsatSummary.AiRatedCount})" : "AI: —";
                return $"{CsatSummary.TotalRatedTickets} lượt • {itPart} • {aiPart}";
            }
        }

        public async Task LoadCsatSummaryAsync(int days = 30)
        {
            try
            {
                var summary = await _apiClient.GetCsatSummaryAsync(days);
                if (summary == null) return;

                Dispatcher.UIThread.Invoke(() =>
                {
                    CsatSummary = summary;
                    RecentRatedTickets.Clear();
                    foreach (var item in summary.RecentRatings)
                    {
                        RecentRatedTickets.Add(item);
                    }
                    OnPropertyChanged(nameof(HasCsatRatings));
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Lỗi tải thống kê CSAT: {ex.Message}");
            }
        }

        public bool HasNotifications => Notifications.Count > 0;
        public bool HasNoNotifications => Notifications.Count == 0;

        public void AddNotification(string machine, string user, string title, string tag, string dotColor, string tagBg, string tagFg, string? timeStr = null, int? ticketId = null)
        {
            Dispatcher.UIThread.Invoke(() =>
            {
                if (ticketId.HasValue && Notifications.Any(n => n.TicketId == ticketId.Value))
                {
                    return;
                }

                Notifications.Insert(0, new IncidentFeedItem
                {
                    TimeStr = timeStr ?? DateTime.Now.ToString("HH:mm"),
                    MachineName = machine,
                    UserName = user,
                    Title = title,
                    Tag = tag,
                    TagBackground = tagBg,
                    TagForeground = tagFg,
                    DotColor = dotColor,
                    TicketId = ticketId
                });

                if (Notifications.Count > 50)
                {
                    Notifications.RemoveAt(Notifications.Count - 1);
                }

                OnPropertyChanged(nameof(HasNotifications));
                OnPropertyChanged(nameof(HasNoNotifications));
            });
        }

        public void MarkAllNotificationsAsRead()
        {
            Notifications.Clear();
            OnPropertyChanged(nameof(HasNotifications));
            OnPropertyChanged(nameof(HasNoNotifications));

            foreach (var ticket in Tickets)
            {
                ticket.IsRead = true;
            }

            _ = _apiClient.MarkAllTicketsAsReadAsync();
        }

        public void AddIncident(string machine, string user, string title, string tag, string dotColor, string tagBg, string tagFg, int? ticketId = null)
        {
            Dispatcher.UIThread.Invoke(() =>
            {
                LiveIncidents.Insert(0, new IncidentFeedItem
                {
                    TimeStr = DateTime.Now.ToString("HH:mm"),
                    MachineName = machine,
                    UserName = user,
                    Title = title,
                    Tag = tag,
                    TagBackground = tagBg,
                    TagForeground = tagFg,
                    DotColor = dotColor,
                    TicketId = ticketId
                });

                if (LiveIncidents.Count > 30)
                {
                    LiveIncidents.RemoveAt(LiveIncidents.Count - 1);
                }
            });

            AddNotification(machine, user, title, tag, dotColor, tagBg, tagFg, ticketId: ticketId);
        }

        // IT bấm hoàn tất Ticket
        public async Task ResolveTicketAsync(int ticketId)
        {
            if (_hubService.IsConnected)
            {
                try
                {
                    await _hubService.ResolveTicketAsync(ticketId);
                }
                catch (Exception ex)
                {
                    _ = DeskPilot.Admin.Avalonia.Services.ModalDialogService.ShowErrorAsync(
                        "Lỗi Đóng Phiếu",
                        $"Không thể cập nhật trạng thái phiếu: {CleanHubError(ex)}");
                }
            }
        }
    }
}
