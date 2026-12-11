using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class AlertsSlaView : UserControl
{
    private DashboardViewModel? Vm => DataContext as DashboardViewModel;

    private readonly List<(string Priority, TextBox TargetBox, TextBox WarnBox, CheckBox EscalateBox)> _slaInputs = new();

    public AlertsSlaView()
    {
        InitializeComponent();
        AttachedToVisualTree += async (_, _) =>
        {
            if (Vm != null)
            {
                await Vm.LoadAlertsSlaDataAsync();
                PopulateSlaEditor();
                PopulateEmailForm();
            }
        };
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        await Vm.LoadAlertsSlaDataAsync();
        PopulateSlaEditor();
        PopulateEmailForm();
    }

    private void SwitchSubTab(string tab)
    {
        PanelRules.IsVisible = tab == "Rules";
        PanelSla.IsVisible = tab == "Sla";
        PanelEmail.IsVisible = tab == "Email";
        PanelEvents.IsVisible = tab == "Events";
        BtnAddRule.IsVisible = tab == "Rules" && (Vm?.CanManageAlerts ?? false);

        SetTabStyle(TabRulesBtn, tab == "Rules");
        SetTabStyle(TabSlaBtn, tab == "Sla");
        SetTabStyle(TabEmailBtn, tab == "Email");
        SetTabStyle(TabEventsBtn, tab == "Events");

        if (tab == "Sla") PopulateSlaEditor();
        if (tab == "Email") PopulateEmailForm();
    }

    private static void SetTabStyle(Button btn, bool active)
    {
        btn.Classes.Set("btnPrimary", active);
        btn.Classes.Set("btnGhost", !active);
    }

    private void TabRules_Click(object? sender, RoutedEventArgs e) => SwitchSubTab("Rules");
    private void TabSla_Click(object? sender, RoutedEventArgs e) => SwitchSubTab("Sla");
    private void TabEmail_Click(object? sender, RoutedEventArgs e) => SwitchSubTab("Email");
    private void TabEvents_Click(object? sender, RoutedEventArgs e) => SwitchSubTab("Events");

    // ==================== MANUAL RUNNERS ====================

    private async void BtnRunSlaScan_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var (ok, msg) = await Vm.RunSlaScanNowAsync();
        if (ok) await ModalDialogService.ShowSuccessAsync("Quét SLA hoàn tất", msg);
        else await ModalDialogService.ShowErrorAsync("Lỗi quét SLA", msg);
    }

    private async void BtnRunReminders_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var (ok, msg) = await Vm.RunRemindersNowAsync();
        if (ok) await ModalDialogService.ShowSuccessAsync("Quét nhắc lịch & Mượn trả", msg);
        else await ModalDialogService.ShowErrorAsync("Lỗi quét nhắc lịch", msg);
    }

    // ==================== ALERT RULE EDITOR ====================

    private void BtnAddRule_Click(object? sender, RoutedEventArgs e) => OpenRuleEditor(null);

    private void BtnEditRule_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: AlertRuleDto rule })
            OpenRuleEditor(rule);
    }

    private async void BtnToggleRule_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || sender is not Button { Tag: AlertRuleDto rule }) return;
        var req = new AlertRuleUpsertRequest
        {
            Name = rule.Name,
            Description = rule.Description,
            MetricType = rule.MetricType,
            ThresholdValue = rule.ThresholdValue,
            DurationSeconds = rule.DurationSeconds,
            CooldownMinutes = rule.CooldownMinutes,
            Priority = rule.Priority,
            Category = rule.Category,
            AutoRemediateCommand = rule.AutoRemediateCommand,
            CreateTicketOnTrigger = rule.CreateTicketOnTrigger,
            SendEmailOnTrigger = rule.SendEmailOnTrigger,
            CriticalMachinesOnly = rule.CriticalMachinesOnly,
            IsEnabled = !rule.IsEnabled
        };

        var (ok, err) = await Vm.UpdateAlertRuleAsync(rule.Id, req);
        if (!ok) await ModalDialogService.ShowErrorAsync("Không thể cập nhật", err ?? "Có lỗi xảy ra.");
    }

    private async void BtnDeleteRule_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null || sender is not Button { Tag: AlertRuleDto rule }) return;
        var confirmed = await ModalDialogService.ShowConfirmAsync(
            "Xóa quy tắc cảnh báo",
            $"Bạn có chắc chắn muốn xóa Alert Rule '{rule.Name}'?");
        if (!confirmed) return;

        var (ok, err) = await Vm.DeleteAlertRuleAsync(rule.Id);
        if (!ok) await ModalDialogService.ShowErrorAsync("Không thể xóa", err ?? "Có lỗi xảy ra.");
    }

    private void OpenRuleEditor(AlertRuleDto? existing)
    {
        var vm = Vm;
        if (vm == null) return;

        bool isEdit = existing != null;
        var txtName = new TextBox { Text = existing?.Name ?? "", PlaceholderText = "vd: RAM vượt 90% trong 5 phút" };
        var txtDesc = new TextBox { Text = existing?.Description ?? "", PlaceholderText = "Mô tả ngắn mục đích của quy tắc" };

        var metricOptions = new[] { "DiskPercent", "CpuPercent", "RamPercent", "SpoolerStopped", "MachineOffline" };
        var cmbMetric = new ComboBox
        {
            ItemsSource = metricOptions,
            SelectedItem = existing?.MetricType ?? "CpuPercent",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var txtThreshold = new TextBox { Text = (existing?.ThresholdValue ?? 90).ToString("0") };
        var txtDuration = new TextBox { Text = (existing?.DurationSeconds ?? 180).ToString() };
        var txtCooldown = new TextBox { Text = (existing?.CooldownMinutes ?? 30).ToString() };

        var cmbPriority = new ComboBox
        {
            ItemsSource = TicketPriorityLevels.All,
            SelectedItem = existing?.Priority ?? TicketPriorityLevels.High,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var cmbCategory = new ComboBox
        {
            ItemsSource = TicketCategories.All,
            SelectedItem = existing?.Category ?? TicketCategories.Hardware,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var cmdOptions = new[] { "(Không chạy lệnh)", RemoteCommands.ClearTempFiles, RemoteCommands.RestartSpooler, RemoteCommands.FlushDns };
        var cmbCommand = new ComboBox
        {
            ItemsSource = cmdOptions,
            SelectedItem = string.IsNullOrWhiteSpace(existing?.AutoRemediateCommand) ? "(Không chạy lệnh)" : existing.AutoRemediateCommand,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        var chkCreateTicket = new CheckBox { Content = "Tự động tạo Ticket khi vượt ngưỡng", IsChecked = existing?.CreateTicketOnTrigger ?? true };
        var chkSendEmail = new CheckBox { Content = "Gửi Email cảnh báo Outbound", IsChecked = existing?.SendEmailOnTrigger ?? true };
        var chkCriticalOnly = new CheckBox { Content = "Chỉ áp dụng cho máy chủ / máy quan trọng (IsCritical)", IsChecked = existing?.CriticalMachinesOnly ?? false };
        var chkEnabled = new CheckBox { Content = "Kích hoạt quy tắc này", IsChecked = existing?.IsEnabled ?? true };

        var errorText = new TextBlock { Foreground = Brushes.Crimson, FontSize = 12, IsVisible = false, TextWrapping = TextWrapping.Wrap };

        var btnCancel = new Button { Content = "Hủy" };
        btnCancel.Classes.Add("btnGhost");
        btnCancel.Click += (_, _) => ModalDialogService.CloseCustomModal();

        var btnSave = new Button { Content = isEdit ? "Lưu thay đổi" : "Tạo quy tắc" };
        btnSave.Classes.Add("btnPrimary");
        btnSave.Click += async (_, _) =>
        {
            errorText.IsVisible = false;
            if (string.IsNullOrWhiteSpace(txtName.Text))
            {
                errorText.Text = "Vui lòng nhập tên quy tắc.";
                errorText.IsVisible = true;
                return;
            }

            double.TryParse(txtThreshold.Text, out var threshold);
            int.TryParse(txtDuration.Text, out var duration);
            int.TryParse(txtCooldown.Text, out var cooldown);
            var selectedCmd = cmbCommand.SelectedItem?.ToString();

            var req = new AlertRuleUpsertRequest
            {
                Name = txtName.Text.Trim(),
                Description = txtDesc.Text?.Trim() ?? "",
                MetricType = cmbMetric.SelectedItem?.ToString() ?? "CpuPercent",
                ThresholdValue = threshold <= 0 ? 90 : threshold,
                DurationSeconds = duration <= 0 ? 180 : duration,
                CooldownMinutes = cooldown <= 0 ? 30 : cooldown,
                Priority = cmbPriority.SelectedItem?.ToString() ?? TicketPriorityLevels.High,
                Category = cmbCategory.SelectedItem?.ToString() ?? TicketCategories.Hardware,
                AutoRemediateCommand = selectedCmd == "(Không chạy lệnh)" ? null : selectedCmd,
                CreateTicketOnTrigger = chkCreateTicket.IsChecked == true,
                SendEmailOnTrigger = chkSendEmail.IsChecked == true,
                CriticalMachinesOnly = chkCriticalOnly.IsChecked == true,
                IsEnabled = chkEnabled.IsChecked == true
            };

            var (ok, err) = isEdit && existing != null
                ? await vm.UpdateAlertRuleAsync(existing.Id, req)
                : await vm.CreateAlertRuleAsync(req);

            if (ok) ModalDialogService.CloseCustomModal();
            else
            {
                errorText.Text = err ?? "Có lỗi xảy ra.";
                errorText.IsVisible = true;
            }
        };

        var rowMetric = new Grid { ColumnDefinitions = new ColumnDefinitions("*,100,110,110"), ColumnSpacing = 8 };
        rowMetric.Children.Add(Labeled("Loại chỉ số", cmbMetric, 0));
        rowMetric.Children.Add(Labeled("Ngưỡng (%)", txtThreshold, 1));
        rowMetric.Children.Add(Labeled("Kéo dài (giây)", txtDuration, 2));
        rowMetric.Children.Add(Labeled("Cooldown (p)", txtCooldown, 3));

        var rowMeta = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 8 };
        rowMeta.Children.Add(Labeled("Mức ưu tiên", cmbPriority, 0));
        rowMeta.Children.Add(Labeled("Nhóm sự cố", cmbCategory, 1));
        rowMeta.Children.Add(Labeled("Auto-Remediation", cmbCommand, 2));

        var form = new StackPanel { Spacing = 10 };
        form.Children.Add(new TextBlock
        {
            Text = isEdit ? "Chỉnh sửa Alert Rule" : "Tạo Alert Rule mới",
            FontSize = 17,
            FontWeight = FontWeight.Bold
        });
        form.Children.Add(new TextBlock { Text = "Tên quy tắc", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(txtName);
        form.Children.Add(new TextBlock { Text = "Mô tả", FontSize = 12, FontWeight = FontWeight.SemiBold });
        form.Children.Add(txtDesc);
        form.Children.Add(rowMetric);
        form.Children.Add(rowMeta);
        form.Children.Add(chkCreateTicket);
        form.Children.Add(chkSendEmail);
        form.Children.Add(chkCriticalOnly);
        form.Children.Add(chkEnabled);
        form.Children.Add(errorText);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
        actions.Children.Add(btnCancel);
        actions.Children.Add(btnSave);
        form.Children.Add(actions);

        ModalDialogService.ShowCustomModal(new Border
        {
            Width = 580,
            Padding = new Thickness(24),
            CornerRadius = new CornerRadius(14),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
            BorderThickness = new Thickness(1),
            Child = form
        });
    }

    private static StackPanel Labeled(string label, Control control, int col)
    {
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeight.SemiBold });
        panel.Children.Add(control);
        Grid.SetColumn(panel, col);
        return panel;
    }

    // ==================== SLA POLICIES ====================

    private void PopulateSlaEditor()
    {
        SlaPolicyEditorRows.Children.Clear();
        _slaInputs.Clear();
        if (Vm == null) return;

        foreach (var policy in Vm.SlaPolicies)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("150,180,180,*"), ColumnSpacing = 12 };

            var badge = new Border
            {
                Background = Brush.Parse(policy.Priority switch
                {
                    "Critical" => "#FEE2E2",
                    "High" => "#FFEDD5",
                    "Low" => "#F1F5F9",
                    _ => "#EFF6FF"
                }),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = $"{policy.PriorityDisplay} ({policy.Priority})",
                    FontWeight = FontWeight.SemiBold,
                    FontSize = 12.5,
                    Foreground = Brush.Parse(policy.Priority switch
                    {
                        "Critical" => "#B91C1C",
                        "High" => "#C2410C",
                        "Low" => "#475569",
                        _ => "#1D4ED8"
                    })
                }
            };
            Grid.SetColumn(badge, 0);

            var txtTarget = new TextBox { Text = policy.TargetMinutes.ToString(), Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
            Grid.SetColumn(txtTarget, 1);

            var txtWarn = new TextBox { Text = policy.WarningBeforeMinutes.ToString(), Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
            Grid.SetColumn(txtWarn, 2);

            var chkEscalate = new CheckBox
            {
                Content = "Tự leo thang lên SuperAdmin khi quá hạn",
                IsChecked = policy.AutoEscalate,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(chkEscalate, 3);

            grid.Children.Add(badge);
            grid.Children.Add(txtTarget);
            grid.Children.Add(txtWarn);
            grid.Children.Add(chkEscalate);

            SlaPolicyEditorRows.Children.Add(new Border
            {
                BorderBrush = new SolidColorBrush(Color.Parse("#E2E8F0")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 10),
                Background = Brushes.White,
                Child = grid
            });

            _slaInputs.Add((policy.Priority, txtTarget, txtWarn, chkEscalate));
        }
    }

    private async void BtnSaveSla_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var list = new List<SlaPolicyDto>();
        foreach (var (priority, targetBox, warnBox, escBox) in _slaInputs)
        {
            int.TryParse(targetBox.Text, out var target);
            int.TryParse(warnBox.Text, out var warn);
            list.Add(new SlaPolicyDto
            {
                Priority = priority,
                TargetMinutes = target <= 0 ? 60 : target,
                WarningBeforeMinutes = warn <= 0 ? 15 : warn,
                AutoEscalate = escBox.IsChecked == true
            });
        }

        var (ok, err) = await Vm.SaveSlaPoliciesAsync(list);
        if (ok)
        {
            TxtSlaStatus.Foreground = Brush.Parse("#059669");
            TxtSlaStatus.Text = $"✓ Đã lưu chính sách SLA lúc {DateTime.Now:HH:mm:ss}.";
        }
        else
        {
            TxtSlaStatus.Foreground = Brushes.Crimson;
            TxtSlaStatus.Text = $"✗ Lỗi: {err}";
        }
    }

    // ==================== EMAIL SMTP FORM ====================

    private void PopulateEmailForm()
    {
        if (Vm == null) return;
        var cfg = Vm.EmailNotificationConfig;

        ChkEmailEnabled.IsChecked = cfg.IsEnabled;
        TxtSmtpHost.Text = cfg.SmtpHost;
        TxtSmtpPort.Text = cfg.SmtpPort.ToString();
        ChkSmtpSsl.IsChecked = cfg.EnableSsl;
        TxtSmtpUser.Text = cfg.Username;
        TxtSmtpPass.Text = string.Empty;
        TxtSmtpPass.PlaceholderText = cfg.HasPassword
            ? "Đã lưu mật khẩu (để trống nếu giữ nguyên)"
            : "Nhập mật khẩu / App Password SMTP";
        TxtFromEmail.Text = cfg.FromAddress;
        TxtFromName.Text = cfg.FromName;
        TxtRecipients.Text = cfg.Recipients;
        ChkNotifyBorrower.IsChecked = cfg.NotifyBorrowerOnLoanDue;
        BannerFallbackEmail.IsVisible = cfg.UsingFallbackConfig;

        var evs = new HashSet<string>(cfg.SubscribedEvents ?? new List<string>(), StringComparer.OrdinalIgnoreCase);
        ChkEvCriticalAlert.IsChecked = evs.Contains(NotificationEventTypes.CriticalAlert);
        ChkEvAutoRemediation.IsChecked = evs.Contains(NotificationEventTypes.AutoRemediation);
        ChkEvMachineOffline.IsChecked = evs.Contains(NotificationEventTypes.MachineOffline);
        ChkEvSlaWarning.IsChecked = evs.Contains(NotificationEventTypes.SlaWarning);
        ChkEvSlaBreach.IsChecked = evs.Contains(NotificationEventTypes.SlaBreach);
        ChkEvBorrowDueSoon.IsChecked = evs.Contains(NotificationEventTypes.BorrowDueSoon);
        ChkEvBorrowOverdue.IsChecked = evs.Contains(NotificationEventTypes.BorrowOverdue);
    }

    private EmailNotificationConfigDto BuildEmailConfigFromForm()
    {
        int.TryParse(TxtSmtpPort.Text, out var port);
        var events = new List<string>();
        if (ChkEvCriticalAlert.IsChecked == true) events.Add(NotificationEventTypes.CriticalAlert);
        if (ChkEvAutoRemediation.IsChecked == true) events.Add(NotificationEventTypes.AutoRemediation);
        if (ChkEvMachineOffline.IsChecked == true) events.Add(NotificationEventTypes.MachineOffline);
        if (ChkEvSlaWarning.IsChecked == true) events.Add(NotificationEventTypes.SlaWarning);
        if (ChkEvSlaBreach.IsChecked == true) events.Add(NotificationEventTypes.SlaBreach);
        if (ChkEvBorrowDueSoon.IsChecked == true) events.Add(NotificationEventTypes.BorrowDueSoon);
        if (ChkEvBorrowOverdue.IsChecked == true) events.Add(NotificationEventTypes.BorrowOverdue);

        return new EmailNotificationConfigDto
        {
            IsEnabled = ChkEmailEnabled.IsChecked == true,
            SmtpHost = TxtSmtpHost.Text?.Trim() ?? "",
            SmtpPort = port is >= 1 and <= 65535 ? port : 587,
            EnableSsl = ChkSmtpSsl.IsChecked == true,
            Username = TxtSmtpUser.Text?.Trim() ?? "",
            Password = TxtSmtpPass.Text ?? "",
            FromAddress = TxtFromEmail.Text?.Trim() ?? "",
            FromName = TxtFromName.Text?.Trim() ?? "DeskPilot IT Alerts",
            Recipients = TxtRecipients.Text?.Trim() ?? "",
            NotifyBorrowerOnLoanDue = ChkNotifyBorrower.IsChecked == true,
            SubscribedEvents = events
        };
    }

    private async void BtnSaveEmail_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var cfg = BuildEmailConfigFromForm();
        var (ok, err) = await Vm.SaveEmailConfigAsync(cfg);
        if (ok)
        {
            PopulateEmailForm();
            TxtEmailStatus.Foreground = Brush.Parse("#059669");
            TxtEmailStatus.Text = $"✓ Đã lưu cấu hình Email SMTP lúc {DateTime.Now:HH:mm:ss}.";
        }
        else
        {
            TxtEmailStatus.Foreground = Brushes.Crimson;
            TxtEmailStatus.Text = $"✗ Lưu thất bại: {err}";
        }
    }

    private async void BtnSendTestEmail_Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        BtnSendTestEmail.IsEnabled = false;
        TxtEmailStatus.Foreground = Brush.Parse("#2563EB");
        TxtEmailStatus.Text = "⏳ Đang gửi Email kiểm tra kết nối SMTP...";

        try
        {
            var (ok, msg) = await Vm.SendTestEmailAsync(TxtTestTargetEmail.Text?.Trim());
            TxtEmailStatus.Foreground = ok ? Brush.Parse("#059669") : Brushes.Crimson;
            TxtEmailStatus.Text = ok ? $"✓ {msg}" : $"✗ {msg}";
        }
        finally
        {
            BtnSendTestEmail.IsEnabled = true;
        }
    }
}
