using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.SignalR.Client;

namespace DeskPilot.Admin.Avalonia.Services;

/// <summary>
/// Encapsulates the SignalR HubConnection, automatic reconnect/retry loop,
/// and typed hub invocations for the Admin client.
/// </summary>
public sealed class SupportHubService : IAsyncDisposable
{
    private readonly string _serverUrl;
    private readonly string _apiKey;
    private string? _accessToken;
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private HubConnection? _hubConnection;
    private int _retryLoopRunning;

    public SupportHubService(string serverUrl, string apiKey)
    {
        _serverUrl = serverUrl;
        _apiKey = apiKey;
    }

    public async Task RestartWithTokenAsync(string? accessToken)
    {
        _accessToken = string.IsNullOrWhiteSpace(accessToken) ? null : accessToken.Trim();
        if (_hubConnection != null)
        {
            try { await _hubConnection.DisposeAsync(); } catch { }
            _hubConnection = null;
        }
        if (!string.IsNullOrEmpty(_accessToken))
        {
            await StartAsync();
        }
    }

    public async Task StopAsync()
    {
        _accessToken = null;
        if (_hubConnection != null)
        {
            try { await _hubConnection.DisposeAsync(); } catch { }
            _hubConnection = null;
        }
    }

    public bool IsConnected => _hubConnection is { State: HubConnectionState.Connected };

    public event Action<MachineStatusDto>? MachineStatusReceived;
    public event Action<TicketDto>? NewTicketReceived;
    public event Action<int>? TicketResolvedReceived;
    public event Action? AllTicketsMarkedReadReceived;
    public event Action<string>? MachineWentOfflineReceived;
    public event Action<string, string, bool, string>? CommandFeedbackReceived;
    public event Action<ActionLogDto>? NewActionLogReceived;
    public event Action<ChatMessageDto>? ChatMessageReceived;
    public event Action<TicketDto>? TicketRatingReceived;
    public event Action<TicketDto>? TicketUpdatedReceived;
    public event Action<AlertEventDto>? AlertEventReceived;
    public event Action<RemoteScreenshotResponseDto>? ScreenshotResultReceived;
    public event Func<Task>? ConnectedOrReconnected;

    public Task StartAsync()
    {
        if (_hubConnection != null) return Task.CompletedTask;

        _hubConnection = new HubConnectionBuilder()
            .WithUrl(_serverUrl, options =>
            {
                if (!string.IsNullOrEmpty(_accessToken))
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(_accessToken);
                }
                else if (!string.IsNullOrEmpty(_apiKey))
                {
                    options.Headers[HubHeaders.ApiKey] = _apiKey;
                }
                options.Headers[HubHeaders.OperatorName] = Environment.UserName;
            })
            .WithAutomaticReconnect(new[]
            {
                TimeSpan.Zero,
                TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(10)
            })
            .Build();

        RegisterHandlers(_hubConnection);

        _hubConnection.Reconnecting += error =>
        {
            Debug.WriteLine("[Admin SignalR] Mất kết nối, đang thử lại...");
            return Task.CompletedTask;
        };

        _hubConnection.Reconnected += async connectionId =>
        {
            Debug.WriteLine("[Admin SignalR] Đã kết nối lại Server!");
            if (ConnectedOrReconnected != null)
            {
                await ConnectedOrReconnected.Invoke();
            }
        };

        _hubConnection.Closed += error =>
        {
            Debug.WriteLine("[Admin SignalR] Kết nối đóng, đang chờ thử lại...");
            _ = ConnectWithRetryAsync();
            return Task.CompletedTask;
        };

        _ = ConnectWithRetryAsync();
        return Task.CompletedTask;
    }

    private void RegisterHandlers(HubConnection hub)
    {
        hub.On<MachineStatusDto>("ReceiveMachineStatus", status => MachineStatusReceived?.Invoke(status));
        hub.On<TicketDto>("ReceiveNewTicket", ticket => NewTicketReceived?.Invoke(ticket));
        hub.On<int>("TicketResolved", id => TicketResolvedReceived?.Invoke(id));
        hub.On("AllTicketsMarkedRead", () => AllTicketsMarkedReadReceived?.Invoke());
        hub.On<string>("MachineWentOffline", machineName => MachineWentOfflineReceived?.Invoke(machineName));
        hub.On<string, string, bool, string>("ReceiveCommandFeedback",
            (machineName, commandName, isSuccess, message) =>
                CommandFeedbackReceived?.Invoke(machineName, commandName, isSuccess, message));
        hub.On<ActionLogDto>("ReceiveNewActionLog", log => NewActionLogReceived?.Invoke(log));
        hub.On<ChatMessageDto>("ReceiveChatMessage", msg => ChatMessageReceived?.Invoke(msg));
        hub.On<TicketDto>("ReceiveTicketRating", ticket => TicketRatingReceived?.Invoke(ticket));
        hub.On<TicketDto>("ReceiveTicketUpdated", ticket => TicketUpdatedReceived?.Invoke(ticket));
        hub.On<AlertEventDto>("ReceiveAlertEvent", ev => AlertEventReceived?.Invoke(ev));
        hub.On<RemoteScreenshotResponseDto>("ReceiveScreenshotResult", res => ScreenshotResultReceived?.Invoke(res));
    }

    public async Task ConnectWithRetryAsync()
    {
        if (Interlocked.Exchange(ref _retryLoopRunning, 1) == 1) return;

        try
        {
            while (_hubConnection != null && _hubConnection.State != HubConnectionState.Connected)
            {
                if (await TryStartAsync())
                {
                    if (ConnectedOrReconnected != null)
                    {
                        await ConnectedOrReconnected.Invoke();
                    }
                    break;
                }
                await Task.Delay(2000);
            }
        }
        finally
        {
            Interlocked.Exchange(ref _retryLoopRunning, 0);
        }
    }

    private async Task<bool> TryStartAsync()
    {
        if (_hubConnection == null) return false;

        await _connectLock.WaitAsync();
        try
        {
            if (_hubConnection.State == HubConnectionState.Connected) return true;
            if (_hubConnection.State != HubConnectionState.Disconnected) return false;

            await _hubConnection.StartAsync();
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Admin SignalR] Kết nối thất bại: {ex.Message}");
            return false;
        }
        finally
        {
            _connectLock.Release();
        }
    }

    public Task<List<MachineStatusDto>> GetMachinesAsync()
        => InvokeAsync<List<MachineStatusDto>>("GetMachines");

    public Task<List<TicketDto>> GetActiveTicketsAsync()
        => InvokeAsync<List<TicketDto>>("GetActiveTickets");

    public Task<List<ActionLogDto>> GetRecentActionLogsAsync()
        => InvokeAsync<List<ActionLogDto>>("GetRecentActionLogs");

    public Task<List<ChatConversationDto>> GetChatConversationsAsync()
        => InvokeAsync<List<ChatConversationDto>>("GetChatConversations");

    public Task<List<ChatMessageDto>> GetChatHistoryAsync(string machineName, int limit = 50)
        => InvokeAsync<List<ChatMessageDto>>("GetChatHistory", machineName, limit);

    public Task SendCommandToClientAsync(string targetMachine, string commandName)
        => InvokeAsync("SendCommandToClient", targetMachine, commandName);

    public Task ResolveTicketAsync(int ticketId)
        => InvokeAsync("ResolveTicket", ticketId);

    public Task ReplyChatMessageAsync(string machineName, string message, string? imageUrl)
        => InvokeAsync("ReplyChatMessage", machineName, message, imageUrl);

    public Task<RemoteScreenshotRequestDto> RequestRemoteScreenshotAsync(string targetMachine, string? reason = null)
        => InvokeAsync<RemoteScreenshotRequestDto>("RequestRemoteScreenshot", targetMachine, reason);

    private Task<T> InvokeAsync<T>(string methodName, params object?[] args)
    {
        if (_hubConnection == null || _hubConnection.State != HubConnectionState.Connected)
            throw new InvalidOperationException("Chưa kết nối tới SignalR Server.");

        return _hubConnection.InvokeCoreAsync<T>(methodName, args);
    }

    private Task InvokeAsync(string methodName, params object?[] args)
    {
        if (_hubConnection == null || _hubConnection.State != HubConnectionState.Connected)
            throw new InvalidOperationException("Chưa kết nối tới SignalR Server.");

        return _hubConnection.InvokeCoreAsync(methodName, args);
    }

    public async ValueTask DisposeAsync()
    {
        if (_hubConnection != null)
        {
            await _hubConnection.DisposeAsync();
            _hubConnection = null;
        }
        _connectLock.Dispose();
    }
}
