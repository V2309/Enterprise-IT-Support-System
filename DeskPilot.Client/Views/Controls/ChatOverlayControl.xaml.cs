using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DeskPilot.Client.ViewModels;
using Microsoft.Win32;

namespace DeskPilot.Client.Views.Controls
{
    public partial class ChatOverlayControl : UserControl
    {
        private ChatViewModel? _viewModel;

        public ChatOverlayControl()
        {
            InitializeComponent();
            DataContextChanged += OnDataContextChanged;
        }

        public event EventHandler? BackRequested;

        public void FocusInput() => TxtChatInput.Focus();

        public void ScrollToEnd() => ChatScrollViewer.ScrollToEnd();

        private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_viewModel != null)
            {
                _viewModel.RequestScrollToEnd -= OnRequestScrollToEnd;
                _viewModel.ErrorOccurred -= OnErrorOccurred;
            }

            _viewModel = e.NewValue as ChatViewModel;

            if (_viewModel != null)
            {
                _viewModel.RequestScrollToEnd += OnRequestScrollToEnd;
                _viewModel.ErrorOccurred += OnErrorOccurred;
            }
        }

        private void OnRequestScrollToEnd()
        {
            Dispatcher.BeginInvoke(() => ChatScrollViewer.ScrollToEnd());
        }

        private void OnErrorOccurred(string message)
        {
            MessageBox.Show(message, "Lỗi Gửi Tin Nhắn", MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private void BtnBack_Click(object sender, RoutedEventArgs e)
        {
            BackRequested?.Invoke(this, EventArgs.Empty);
        }

        private void TxtChatInput_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && _viewModel?.SendCommand.CanExecute(null) == true)
            {
                _viewModel.SendCommand.Execute(null);
            }
        }

        private void TxtChatInput_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_viewModel == null) return;
            if (e.Key != Key.V || (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control) return;

            if (Clipboard.ContainsImage())
            {
                e.Handled = true;
                var bitmap = Clipboard.GetImage();
                if (bitmap != null)
                {
                    _viewModel.StageBitmap(bitmap);
                    TxtChatInput.Focus();
                }
                return;
            }

            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList();
                foreach (string? file in files)
                {
                    if (string.IsNullOrEmpty(file)) continue;
                    var ext = Path.GetExtension(file)?.ToLowerInvariant();
                    if (ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".bmp")
                    {
                        e.Handled = true;
                        _viewModel.StageImageFile(file);
                        TxtChatInput.Focus();
                        return;
                    }
                }
            }
        }

        private void BtnAttachImage_Click(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null) return;

            var openFileDialog = new OpenFileDialog
            {
                Title = "Chọn hình ảnh gửi IT Support",
                Filter = "Hình ảnh (*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp"
            };

            if (openFileDialog.ShowDialog() != true) return;
            _viewModel.StageImageFile(openFileDialog.FileName);
            TxtChatInput.Focus();
        }

        private void ChatImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement element || element.Tag is not string imageUrl || string.IsNullOrWhiteSpace(imageUrl))
            {
                return;
            }

            try
            {
                var preview = new ImagePreviewWindow(imageUrl)
                {
                    Owner = Window.GetWindow(this)
                };
                preview.ShowDialog();
            }
            catch
            {
                // Ignore preview open failure
            }
        }
    }
}
