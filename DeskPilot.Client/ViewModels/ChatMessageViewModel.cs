using System;
using System.Threading.Tasks;
using System.Windows.Input;
using DeskPilot.Client.Services;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Client.ViewModels
{
    public sealed class ChatMessageViewModel : ViewModelBase
    {
        private readonly ChatMessageDto _dto;
        private readonly RunbookExecutor _runbookExecutor;
        private readonly SignalRClientService _signalRService;

        private bool _isCommandExecuted;
        private bool _isCommandExecuting;
        private bool _commandSucceeded;
        private string _commandButtonText;

        public ChatMessageViewModel(
            ChatMessageDto dto,
            RunbookExecutor runbookExecutor,
            SignalRClientService signalRService)
        {
            _dto = dto;
            _runbookExecutor = runbookExecutor;
            _signalRService = signalRService;

            SuggestedCommandLabel = RemoteCommands.GetDisplayName(dto.SuggestedCommand);

            _commandButtonText = $"▶ Chạy sửa lỗi: {SuggestedCommandLabel}";
            ExecuteSuggestedCommand = new AsyncRelayCommand(
                _ => ExecuteRunbookAsync(),
                _ => HasSuggestedCommand && !IsCommandExecuting && !IsCommandExecuted);
        }

        public int Id => _dto.Id;
        public string SenderName => _dto.SenderName;
        public string Message => _dto.Message;
        public string? ImageUrl => _dto.ImageUrl;
        public string TimeDisplay => _dto.TimeDisplay;
        public bool IsFromAdmin => _dto.IsFromAdmin;
        public bool IsFromAi => _dto.IsFromAi;
        public bool IsMe => !_dto.IsFromAdmin;
        public bool IsHumanAdmin => _dto.IsFromAdmin && !_dto.IsFromAi;
        public bool HasImage => _dto.HasImage;
        public bool HasTextMessage => _dto.HasTextMessage;
        public bool IsPlainTextMessage => HasTextMessage && !IsFromAi;
        public bool IsAiMarkdownMessage => HasTextMessage && IsFromAi;

        public string? SuggestedCommand => _dto.SuggestedCommand;
        public bool HasSuggestedCommand => IsFromAi && !string.IsNullOrWhiteSpace(SuggestedCommand);
        public string SuggestedCommandLabel { get; }

        public string SenderLabel => IsMe
            ? "Bạn"
            : (IsFromAi ? "✨ DeskPilot AI" : $"IT Support ({SenderName})");

        public bool IsCommandExecuting
        {
            get => _isCommandExecuting;
            private set
            {
                if (SetProperty(ref _isCommandExecuting, value))
                {
                    ((AsyncRelayCommand)ExecuteSuggestedCommand).RaiseCanExecuteChanged();
                }
            }
        }

        public bool IsCommandExecuted
        {
            get => _isCommandExecuted;
            private set
            {
                if (SetProperty(ref _isCommandExecuted, value))
                {
                    ((AsyncRelayCommand)ExecuteSuggestedCommand).RaiseCanExecuteChanged();
                }
            }
        }

        public bool CommandSucceeded
        {
            get => _commandSucceeded;
            private set => SetProperty(ref _commandSucceeded, value);
        }

        public string CommandButtonText
        {
            get => _commandButtonText;
            private set => SetProperty(ref _commandButtonText, value);
        }

        public ICommand ExecuteSuggestedCommand { get; }

        private async Task ExecuteRunbookAsync()
        {
            if (string.IsNullOrWhiteSpace(SuggestedCommand)) return;

            IsCommandExecuting = true;
            CommandButtonText = "Đang thực thi...";

            try
            {
                var result = await _runbookExecutor.ExecuteAsync(SuggestedCommand);
                CommandSucceeded = result.IsSuccess;
                IsCommandExecuted = true;
                CommandButtonText = result.IsSuccess
                    ? $"✓ Đã chạy: {SuggestedCommandLabel}"
                    : $"✗ Lỗi: {result.Message}";

                await _signalRService.ReportCommandResultAsync(SuggestedCommand, result.IsSuccess, result.Message);
            }
            catch (Exception ex)
            {
                CommandSucceeded = false;
                IsCommandExecuted = true;
                CommandButtonText = $"✗ Lỗi: {ex.Message}";
            }
            finally
            {
                IsCommandExecuting = false;
            }
        }
    }
}
