using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.AiCopilot;

public partial class AiCopilotDrawer : UserControl
{
    private AiCopilotViewModel? ViewModel => DataContext as AiCopilotViewModel;

    public AiCopilotDrawer()
    {
        InitializeComponent();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && IsVisible)
            {
                TxtInput.Focus();
            }
        };
    }

    private void BtnClose_Click(object? sender, RoutedEventArgs e)
    {
        ViewModel?.Close();
    }

    private void BtnTabChat_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ViewModel.IsTraceTabSelected = false;
        BtnTabChat.Background = Brush.Parse("#EEF2FF");
        BtnTabChat.Foreground = Brush.Parse("#4338CA");
        BtnTabTraces.Background = Brush.Parse("#FFFFFF");
        BtnTabTraces.Foreground = Brush.Parse("#475569");
    }

    private async void BtnTabTraces_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ViewModel.IsTraceTabSelected = true;
        BtnTabTraces.Background = Brush.Parse("#EEF2FF");
        BtnTabTraces.Foreground = Brush.Parse("#4338CA");
        BtnTabChat.Background = Brush.Parse("#FFFFFF");
        BtnTabChat.Foreground = Brush.Parse("#475569");
        await ViewModel.RefreshTracesAsync();
    }

    private async void BtnRefreshTraces_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.RefreshTracesAsync();
        }
    }

    private async void BtnQuickPrompt_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string prompt && !string.IsNullOrWhiteSpace(prompt))
        {
            await SendPromptAsync(prompt);
        }
    }

    private async void TxtInput_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await SendFromInputAsync();
        }
    }

    private async void BtnSend_Click(object? sender, RoutedEventArgs e)
    {
        await SendFromInputAsync();
    }

    private async Task SendFromInputAsync()
    {
        var prompt = TxtInput.Text?.Trim();
        if (string.IsNullOrWhiteSpace(prompt)) return;
        TxtInput.Text = string.Empty;
        await SendPromptAsync(prompt);
    }

    private async Task SendPromptAsync(string prompt)
    {
        if (ViewModel == null || ViewModel.IsBusy) return;
        ViewModel.IsBusy = true;

        MessagesStack.Children.Add(BuildUserBubble(prompt));
        var loadingBorder = BuildLoadingBubble();
        MessagesStack.Children.Add(loadingBorder);
        MessagesScrollViewer.ScrollToEnd();

        try
        {
            var res = await ViewModel.SendCommandAsync(prompt);
            MessagesStack.Children.Remove(loadingBorder);
            MessagesStack.Children.Add(BuildAiResponseBubble(res, ViewModel));
        }
        catch (Exception ex)
        {
            MessagesStack.Children.Remove(loadingBorder);
            MessagesStack.Children.Add(BuildErrorBubble($"Lỗi kết nối: {ex.Message}"));
        }
        finally
        {
            ViewModel.IsBusy = false;
            MessagesScrollViewer.ScrollToEnd();
        }
    }

    private static Border BuildUserBubble(string prompt) => new()
    {
        Background = Brush.Parse("#4F46E5"),
        CornerRadius = new CornerRadius(12, 12, 2, 12),
        Padding = new Thickness(12, 8),
        HorizontalAlignment = HorizontalAlignment.Right,
        MaxWidth = 340,
        Child = new TextBlock
        {
            Text = prompt,
            Foreground = Brushes.White,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap
        }
    };

    private static Border BuildLoadingBubble() => new()
    {
        Background = Brushes.White,
        BorderBrush = Brush.Parse("#E2E8F0"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12, 12, 12, 2),
        Padding = new Thickness(12, 8),
        HorizontalAlignment = HorizontalAlignment.Left,
        Child = new TextBlock
        {
            Text = "✨ AI đang kiểm tra dữ liệu hệ thống...",
            Foreground = Brush.Parse("#64748B"),
            FontSize = 12
        }
    };

    private static Border BuildErrorBubble(string message) => new()
    {
        Background = Brush.Parse("#FEF2F2"),
        BorderBrush = Brush.Parse("#FECACA"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(10, 8),
        Child = new TextBlock
        {
            Text = message,
            Foreground = Brush.Parse("#DC2626"),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        }
    };

    private static Border BuildAiResponseBubble(AdminAiQueryResponse res, AiCopilotViewModel vm)
    {
        var replyText = res.IsSuccess
            ? res.Reply
            : $"Lỗi: {res.ErrorMessage ?? "Không thể kết nối AI Agent."}";

        var aiStack = new StackPanel { Spacing = 8 };
        aiStack.Children.Add(MarkdownRenderer.BuildPanel(replyText));

        if (res.IsSuccess && res.PendingActions.Count > 0)
        {
            foreach (var action in res.PendingActions)
            {
                aiStack.Children.Add(BuildPendingActionCard(action, vm));
            }
        }

        return new Border
        {
            Background = Brushes.White,
            BorderBrush = Brush.Parse("#C7D2FE"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12, 12, 12, 2),
            Padding = new Thickness(12, 10),
            HorizontalAlignment = HorizontalAlignment.Left,
            MaxWidth = 360,
            Child = aiStack
        };
    }

    private static Border BuildPendingActionCard(AdminAiPendingAction action, AiCopilotViewModel vm)
    {
        var cardStack = new StackPanel { Spacing = 6 };
        cardStack.Children.Add(new TextBlock
        {
            Text = action.Title,
            FontWeight = FontWeight.SemiBold,
            FontSize = 12,
            Foreground = Brush.Parse("#1E1B4B"),
            TextWrapping = TextWrapping.Wrap
        });

        if (!string.IsNullOrWhiteSpace(action.Description))
        {
            cardStack.Children.Add(new TextBlock
            {
                Text = action.Description,
                FontSize = 11,
                Foreground = Brush.Parse("#64748B"),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var execBtn = new Button
        {
            Content = "▶ Xác nhận thực thi",
            Background = Brush.Parse("#2563EB"),
            Foreground = Brushes.White,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(10, 5),
            CornerRadius = new CornerRadius(6),
            Cursor = new Cursor(StandardCursorType.Hand),
            HorizontalAlignment = HorizontalAlignment.Left
        };

        execBtn.Click += async (_, _) =>
        {
            execBtn.IsEnabled = false;
            execBtn.Content = "Đang thực thi...";
            var execRes = await vm.ExecuteActionAsync(action);
            execBtn.Background = Brush.Parse(execRes.IsSuccess ? "#16A34A" : "#DC2626");
            execBtn.Content = execRes.IsSuccess ? $"✓ {execRes.Message}" : $"✗ {execRes.Message}";
        };

        cardStack.Children.Add(execBtn);

        return new Border
        {
            Background = Brush.Parse("#F8FAFC"),
            BorderBrush = Brush.Parse("#C7D2FE"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8),
            Child = cardStack
        };
    }
}
