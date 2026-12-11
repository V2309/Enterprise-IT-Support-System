using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        public bool IsAlertsSlaActive => CurrentTab == "AlertsSla";

        public ObservableCollection<SlaPolicyDto> SlaPolicies { get; } = new();
        public ObservableCollection<AlertRuleDto> AlertRules { get; } = new();
        public ObservableCollection<AlertEventDto> AlertEvents { get; } = new();

        private EmailNotificationConfigDto _emailNotificationConfig = new();
        public EmailNotificationConfigDto EmailNotificationConfig
        {
            get => _emailNotificationConfig;
            private set
            {
                _emailNotificationConfig = value;
                OnPropertyChanged();
            }
        }

        public int SlaBreachedCount => Tickets.Count(t => t.IsSlaBreached);
        public int SlaWarningCount => Tickets.Count(t => t.IsSlaWarning);
        public int CriticalTicketsCount => Tickets.Count(t => string.Equals(t.Priority, TicketPriorityLevels.Critical, StringComparison.OrdinalIgnoreCase));
        public bool HasSlaBreached => SlaBreachedCount > 0;
        public int EnabledAlertRulesCount => AlertRules.Count(r => r.IsEnabled);

        private void NotifySlaMetricsChanged()
        {
            OnPropertyChanged(nameof(SlaBreachedCount));
            OnPropertyChanged(nameof(SlaWarningCount));
            OnPropertyChanged(nameof(CriticalTicketsCount));
            OnPropertyChanged(nameof(HasSlaBreached));
            OnPropertyChanged(nameof(EnabledAlertRulesCount));
        }

        public async Task LoadAlertsSlaDataAsync(CancellationToken ct = default)
        {
            try
            {
                var policiesTask = _apiClient.AlertsSla.GetSlaPoliciesAsync(ct);
                var rulesTask = _apiClient.AlertsSla.GetAlertRulesAsync(ct);
                var eventsTask = _apiClient.AlertsSla.GetAlertEventsAsync(100, ct);
                var emailTask = CanManageAlerts
                    ? _apiClient.AlertsSla.GetEmailConfigAsync(ct)
                    : Task.FromResult<EmailNotificationConfigDto?>(null);

                await Task.WhenAll(policiesTask, rulesTask, eventsTask, emailTask);

                var policies = await policiesTask;
                var rules = await rulesTask;
                var events = await eventsTask;
                var emailCfg = await emailTask;

                Dispatcher.UIThread.Invoke(() =>
                {
                    SlaPolicies.Clear();
                    foreach (var p in policies) SlaPolicies.Add(p);

                    AlertRules.Clear();
                    foreach (var r in rules) AlertRules.Add(r);

                    AlertEvents.Clear();
                    foreach (var e in events) AlertEvents.Add(e);

                    if (emailCfg != null) EmailNotificationConfig = emailCfg;
                    NotifySlaMetricsChanged();
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[AlertsSla] Lỗi tải dữ liệu Cảnh báo & SLA: {ex.Message}");
            }
        }

        public async Task<(bool Success, string? ErrorMessage)> SaveSlaPoliciesAsync(List<SlaPolicyDto> policies, CancellationToken ct = default)
        {
            var (ok, err, data) = await _apiClient.AlertsSla.UpdateSlaPoliciesAsync(policies, ct);
            if (ok && data != null)
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    SlaPolicies.Clear();
                    foreach (var p in data) SlaPolicies.Add(p);
                });
            }
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> CreateAlertRuleAsync(AlertRuleUpsertRequest req, CancellationToken ct = default)
        {
            var (ok, err, data) = await _apiClient.AlertsSla.CreateAlertRuleAsync(req, ct);
            if (ok && data != null)
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    AlertRules.Insert(0, data);
                    NotifySlaMetricsChanged();
                });
            }
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> UpdateAlertRuleAsync(Guid id, AlertRuleUpsertRequest req, CancellationToken ct = default)
        {
            var (ok, err, data) = await _apiClient.AlertsSla.UpdateAlertRuleAsync(id, req, ct);
            if (ok && data != null)
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var idx = -1;
                    for (int i = 0; i < AlertRules.Count; i++)
                    {
                        if (AlertRules[i].Id == id) { idx = i; break; }
                    }
                    if (idx >= 0) AlertRules[idx] = data;
                    else AlertRules.Insert(0, data);
                    NotifySlaMetricsChanged();
                });
            }
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> DeleteAlertRuleAsync(Guid id, CancellationToken ct = default)
        {
            var (ok, err) = await _apiClient.AlertsSla.DeleteAlertRuleAsync(id, ct);
            if (ok)
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var item = AlertRules.FirstOrDefault(r => r.Id == id);
                    if (item != null) AlertRules.Remove(item);
                    NotifySlaMetricsChanged();
                });
            }
            return (ok, err);
        }

        public async Task<(bool Success, string? ErrorMessage)> SaveEmailConfigAsync(EmailNotificationConfigDto config, CancellationToken ct = default)
        {
            var (ok, err, data) = await _apiClient.AlertsSla.SaveEmailConfigAsync(config, ct);
            if (ok && data != null)
            {
                Dispatcher.UIThread.Invoke(() => EmailNotificationConfig = data);
            }
            return (ok, err);
        }

        public async Task<(bool Success, string Message)> SendTestEmailAsync(string? targetEmail, CancellationToken ct = default)
        {
            var (ok, err, data) = await _apiClient.AlertsSla.SendTestEmailAsync(targetEmail, ct);
            if (ok && data != null)
                return (data.Success, data.Message);
            return (false, err ?? "Gửi email thử thất bại.");
        }

        public async Task<(bool Success, string Message)> RunSlaScanNowAsync(CancellationToken ct = default)
        {
            var res = await _apiClient.AlertsSla.RunSlaScanAsync(ct);
            await LoadAlertsSlaDataAsync(ct);
            return res;
        }

        public async Task<(bool Success, string Message)> RunRemindersNowAsync(CancellationToken ct = default)
        {
            var (ok, err, data) = await _apiClient.AlertsSla.RunRemindersAsync(ct);
            await LoadAlertsSlaDataAsync(ct);
            if (ok && data != null) return (true, data.Summary);
            return (false, err ?? "Quét nhắc lịch thất bại.");
        }

        public async Task<(bool Success, string? ErrorMessage, TicketDto? Data)> UpdateTicketTriageAsync(
            int ticketId, UpdateTicketTriageRequest request, CancellationToken ct = default)
        {
            var res = await _apiClient.AlertsSla.UpdateTicketTriageAsync(ticketId, request, ct);
            if (res.Success && res.Data != null)
            {
                ApplyUpdatedTicket(res.Data);
            }
            return res;
        }

        public async Task<(bool Success, string? ErrorMessage, TicketDto? Data)> AssignTicketAsync(
            int ticketId, Guid? userId, CancellationToken ct = default)
        {
            var res = await _apiClient.AlertsSla.AssignTicketAsync(ticketId, userId, ct);
            if (res.Success && res.Data != null)
            {
                ApplyUpdatedTicket(res.Data);
            }
            return res;
        }

        public async Task<(bool Success, string? ErrorMessage)> SetMachineCriticalAsync(
            string machineName, bool isCritical, CancellationToken ct = default)
        {
            var res = await _apiClient.AlertsSla.SetMachineCriticalAsync(machineName, isCritical, ct);
            if (res.Success)
            {
                Dispatcher.UIThread.Invoke(() =>
                {
                    var m = FindMachine(machineName);
                    if (m != null) m.IsCritical = isCritical;
                });
            }
            return res;
        }

        private void ApplyUpdatedTicket(TicketDto updated)
        {
            Dispatcher.UIThread.Invoke(() =>
            {
                var idx = -1;
                for (int i = 0; i < Tickets.Count; i++)
                {
                    if (Tickets[i].Id == updated.Id) { idx = i; break; }
                }

                if (idx >= 0) Tickets[idx] = updated;
                else if (updated.Status != "Resolved") Tickets.Insert(0, updated);

                ApplyTicketFilters();
                NotifySlaMetricsChanged();
            });
        }
    }
}
