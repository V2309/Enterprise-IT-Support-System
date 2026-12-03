using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeskPilot.Client.Services;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Client.ViewModels
{
    public sealed class ChatViewModel : ViewModelBase
    {
        private readonly SignalRClientService _signalRService;
        private readonly ChatMediaUploadService _mediaUploadService;
        private readonly RunbookExecutor _runbookExecutor;
        private readonly HashSet<int> _renderedChatIds = new();

        private bool _isHistoryLoaded;
        private string _inputText = string.Empty;
        private bool _isSending;
        private string? _pendingImageFilePath;
        private BitmapSource? _pendingBitmapSource;
        private ImageSource? _pendingAttachmentThumbnail;
        private string _pendingAttachmentName = "Ảnh đính kèm";

        public ChatViewModel(
            SignalRClientService signalRService,
            ChatMediaUploadService mediaUploadService,
            RunbookExecutor runbookExecutor)
        {
            _signalRService = signalRService;
            _mediaUploadService = mediaUploadService;
            _runbookExecutor = runbookExecutor;

            Messages.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsEmpty));

            SendCommand = new AsyncRelayCommand(_ => SendAsync(), _ => CanSend);
            ClearAttachmentCommand = new RelayCommand(_ => ClearPendingAttachment());
        }

        public ObservableCollection<ChatMessageViewModel> Messages { get; } = new();

        public bool IsEmpty => Messages.Count == 0;

        public string InputText
        {
            get => _inputText;
            set
            {
                if (SetProperty(ref _inputText, value))
                {
                    OnPropertyChanged(nameof(IsInputEmpty));
                    OnPropertyChanged(nameof(CanSend));
                    ((AsyncRelayCommand)SendCommand).RaiseCanExecuteChanged();
                }
            }
        }

        public bool IsInputEmpty => string.IsNullOrEmpty(InputText);

        public bool IsSending
        {
            get => _isSending;
            private set
            {
                if (SetProperty(ref _isSending, value))
                {
                    OnPropertyChanged(nameof(CanSend));
                    ((AsyncRelayCommand)SendCommand).RaiseCanExecuteChanged();
                }
            }
        }

        public bool HasPendingAttachment =>
            _pendingBitmapSource != null || !string.IsNullOrEmpty(_pendingImageFilePath);

        public bool CanSend =>
            !IsSending && (!string.IsNullOrWhiteSpace(InputText) || HasPendingAttachment);

        public ImageSource? PendingAttachmentThumbnail
        {
            get => _pendingAttachmentThumbnail;
            private set => SetProperty(ref _pendingAttachmentThumbnail, value);
        }

        public string PendingAttachmentName
        {
            get => _pendingAttachmentName;
            private set => SetProperty(ref _pendingAttachmentName, value);
        }

        public ICommand SendCommand { get; }
        public ICommand ClearAttachmentCommand { get; }

        public event Action? RequestScrollToEnd;
        public event Action<string>? ErrorOccurred;

        public async Task LoadHistoryIfNeededAsync(bool forceIfEmpty = true)
        {
            if (_isHistoryLoaded && (!forceIfEmpty || Messages.Count > 0))
            {
                RequestScrollToEnd?.Invoke();
                return;
            }

            try
            {
                var history = await _signalRService.GetChatHistoryAsync();
                if (history != null && history.Count > 0)
                {
                    _isHistoryLoaded = true;
                    foreach (var msg in history)
                    {
                        AddMessage(msg);
                    }
                    RequestScrollToEnd?.Invoke();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Chat History Error] {ex.Message}");
            }
        }

        public void HandleIncomingMessage(ChatMessageDto msg)
        {
            AddMessage(msg);
            RequestScrollToEnd?.Invoke();
        }

        public void StageImageFile(string filePath)
        {
            if (!File.Exists(filePath)) return;

            _pendingImageFilePath = filePath;
            _pendingBitmapSource = null;

            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(filePath);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();

                PendingAttachmentThumbnail = bitmap;
                PendingAttachmentName = Path.GetFileName(filePath);
                NotifyAttachmentChanged();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Chat Attachment Error] {ex.Message}");
            }
        }

        public void StageBitmap(BitmapSource bitmapSource)
        {
            _pendingBitmapSource = bitmapSource;
            _pendingImageFilePath = null;

            PendingAttachmentThumbnail = bitmapSource;
            PendingAttachmentName = $"Ảnh chụp màn hình ({DateTime.Now:HH:mm:ss})";
            NotifyAttachmentChanged();
        }

        public void ClearPendingAttachment()
        {
            _pendingImageFilePath = null;
            _pendingBitmapSource = null;
            PendingAttachmentThumbnail = null;
            PendingAttachmentName = "Ảnh đính kèm";
            NotifyAttachmentChanged();
        }

        public async Task SendAsync()
        {
            var text = InputText.Trim();
            if (string.IsNullOrEmpty(text) && !HasPendingAttachment) return;

            var pendingBitmap = _pendingBitmapSource;
            var pendingFilePath = _pendingImageFilePath;

            InputText = string.Empty;
            ClearPendingAttachment();
            IsSending = true;

            try
            {
                string? imageUrl = null;
                if (pendingBitmap != null)
                {
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(pendingBitmap));
                    using var stream = new MemoryStream();
                    encoder.Save(stream);
                    stream.Position = 0;

                    var fileName = $"clipboard_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.png";
                    imageUrl = await _mediaUploadService.UploadImageStreamAsync(stream, fileName);
                }
                else if (!string.IsNullOrEmpty(pendingFilePath))
                {
                    imageUrl = await _mediaUploadService.UploadImageAsync(pendingFilePath);
                }

                await _signalRService.SendChatMessageAsync(text, imageUrl);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"Không thể gửi tin nhắn/hình ảnh: {ex.Message}");
            }
            finally
            {
                IsSending = false;
            }
        }

        private void AddMessage(ChatMessageDto msg)
        {
            if (msg.Id > 0 && !_renderedChatIds.Add(msg.Id))
            {
                return;
            }

            Messages.Add(new ChatMessageViewModel(msg, _runbookExecutor, _signalRService));
        }

        private void NotifyAttachmentChanged()
        {
            OnPropertyChanged(nameof(HasPendingAttachment));
            OnPropertyChanged(nameof(CanSend));
            ((AsyncRelayCommand)SendCommand).RaiseCanExecuteChanged();
        }
    }
}
