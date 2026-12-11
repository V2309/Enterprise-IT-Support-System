using System;
using System.Collections.Specialized;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class ChatView : UserControl
{
    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    public ChatView()
    {
        InitializeComponent();

        Loaded += (s, e) =>
        {
            if (ViewModel != null)
            {
                ViewModel.CurrentChatMessages.CollectionChanged += CurrentChatMessages_CollectionChanged;
                _ = ViewModel.LoadChatConversationsAsync();
            }
        };

        Unloaded += (s, e) =>
        {
            if (ViewModel != null)
            {
                ViewModel.CurrentChatMessages.CollectionChanged -= CurrentChatMessages_CollectionChanged;
            }
        };
    }

    private void CurrentChatMessages_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            AdminChatScrollViewer?.ScrollToEnd();
        });
    }

    private async void BtnRefreshConversations_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            await ViewModel.LoadChatConversationsAsync();
        }
    }

    private void ConversationItem_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string machineName && ViewModel != null)
        {
            var conv = ViewModel.ChatConversations.FirstOrDefault(c =>
                c.MachineName.Equals(machineName, StringComparison.OrdinalIgnoreCase));

            if (conv != null)
            {
                ViewModel.SelectedConversation = conv;
            }
        }
    }

    private void TxtAdminChatInput_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            SendAdminMessage();
        }
    }

    private void BtnSendAdminMessage_Click(object? sender, RoutedEventArgs e)
    {
        SendAdminMessage();
    }

    private async void BtnRequestScreenshot_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel?.SelectedConversation == null) return;
        var machine = ViewModel.SelectedConversation.MachineName;
        var user = ViewModel.SelectedConversation.UserName;

        bool confirmed = await ModalDialogService.ShowConfirmAsync(
            "Yêu Cầu Chụp Màn Hình (Có Xin Phép)",
            $"Gửi yêu cầu chụp màn hình tới máy '{machine}' ({user})?\nNhân viên sẽ thấy hộp thoại hỏi ý kiến trước khi ảnh được chụp và gửi lên.",
            "Gửi yêu cầu", "Hủy");

        if (!confirmed) return;

        await ViewModel.RequestRemoteScreenshotAsync(machine, "IT hỗ trợ kiểm tra lỗi qua phiên Chat");
    }

    private void ChatImage_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control el && el.Tag is string url && !string.IsNullOrEmpty(url))
        {
            ShowImageLightbox(url);
        }
    }

    private void ShowImageLightbox(string imageUrl)
    {
        var border = new Border
        {
            MaxWidth = 900,
            MaxHeight = 650,
            Background = Brushes.White,
            CornerRadius = new CornerRadius(14),
            BoxShadow = BoxShadows.Parse("0 10 32 0 #330F172A"),
            Padding = new Thickness(16)
        };

        var stack = new StackPanel { Spacing = 12 };

        var header = new DockPanel { LastChildFill = true };
        var title = new TextBlock
        {
            Text = "Chi tiết ảnh chụp màn hình",
            FontWeight = FontWeight.Bold,
            FontSize = 14,
            Foreground = Brush.Parse("#202938"),
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(title, Dock.Left);

        var closeBtn = new Button
        {
            Content = "✕ Đóng",
            Classes = { "btnGhost" },
            Padding = new Thickness(12, 4),
            HorizontalAlignment = HorizontalAlignment.Right,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        DockPanel.SetDock(closeBtn, Dock.Right);
        closeBtn.Click += (s, e) => ModalDialogService.CloseCustomModal();

        header.Children.Add(title);
        header.Children.Add(closeBtn);
        stack.Children.Add(header);

        var imgBorder = new Border
        {
            CornerRadius = new CornerRadius(10),
            ClipToBounds = true,
            Background = Brush.Parse("#F5F7FB")
        };

        var img = new Image
        {
            Stretch = Stretch.Uniform,
            MaxHeight = 560
        };
        ImageHelper.SetSourceUrl(img, imageUrl);
        imgBorder.Child = img;
        stack.Children.Add(imgBorder);

        border.Child = stack;

        ModalDialogService.ShowCustomModal(border);
    }

    private async void SendAdminMessage()
    {
        if (ViewModel?.SelectedConversation == null) return;

        string text = TxtAdminChatInput.Text?.Trim() ?? "";
        if (string.IsNullOrEmpty(text)) return;

        TxtAdminChatInput.Text = "";
        await ViewModel.SendChatMessageAsync(text);
    }
}
