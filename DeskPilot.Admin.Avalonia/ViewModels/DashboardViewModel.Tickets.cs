using DeskPilot.Shared;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using Avalonia.Threading;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        public ObservableCollection<TicketDto> Tickets { get; set; } = new();
        public ObservableCollection<IncidentFeedItem> LiveIncidents { get; set; } = new();

        public void AddIncident(string machine, string user, string title, string tag, string dotColor, string tagBg, string tagFg)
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
                    DotColor = dotColor
                });

                if (LiveIncidents.Count > 30)
                {
                    LiveIncidents.RemoveAt(LiveIncidents.Count - 1);
                }
            });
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
