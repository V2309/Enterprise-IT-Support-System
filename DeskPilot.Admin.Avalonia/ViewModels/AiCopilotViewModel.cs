using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.ViewModels;

/// <summary>
/// ViewModel for the Admin AI Copilot drawer, decoupled from MainWindow code-behind.
/// </summary>
public class AiCopilotViewModel : INotifyPropertyChanged
{
    private readonly AdminApiClient _apiClient;
    private bool _isOpen;
    private bool _isBusy;
    private bool _isTraceTabSelected;

    public AiCopilotViewModel(AdminApiClient apiClient)
    {
        _apiClient = apiClient;
    }

    public ObservableCollection<AiAgentTraceDto> Traces { get; } = new();

    public bool IsTraceTabSelected
    {
        get => _isTraceTabSelected;
        set
        {
            if (_isTraceTabSelected != value)
            {
                _isTraceTabSelected = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsChatTabSelected));
            }
        }
    }

    public bool IsChatTabSelected => !IsTraceTabSelected;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsOpen
    {
        get => _isOpen;
        set
        {
            if (_isOpen != value)
            {
                _isOpen = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (_isBusy != value)
            {
                _isBusy = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanSend));
            }
        }
    }

    public bool CanSend => !IsBusy;

    public void Toggle() => IsOpen = !IsOpen;

    public void Close() => IsOpen = false;

    public Task<AdminAiQueryResponse> SendCommandAsync(string prompt, CancellationToken ct = default)
        => _apiClient.SendAdminAiCommandAsync(prompt, ct);

    public Task<AdminAiExecuteActionResult> ExecuteActionAsync(AdminAiPendingAction action, CancellationToken ct = default)
        => _apiClient.ExecuteAiActionAsync(action, ct);

    public async Task RefreshTracesAsync(CancellationToken ct = default)
    {
        var items = await _apiClient.GetAiTracesAsync(30, ct);
        Traces.Clear();
        foreach (var item in items)
        {
            Traces.Add(item);
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
