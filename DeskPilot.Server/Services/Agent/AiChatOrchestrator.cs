using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Services.Chat;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services.Agent
{
    /// <summary>
    /// Runs background AI L1 support replies for incoming client chat messages.
    /// </summary>
    public class AiChatOrchestrator
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<AiChatOrchestrator> _logger;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _machineLocks = new(StringComparer.OrdinalIgnoreCase);

        public AiChatOrchestrator(IServiceScopeFactory scopeFactory, ILogger<AiChatOrchestrator> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        public void EnqueueReply(string machineName, string userName, string message, string? imageUrl)
        {
            _ = ProcessReplyAsync(machineName, userName, message, imageUrl);
        }

        private async Task ProcessReplyAsync(string machineName, string userName, string message, string? imageUrl)
        {
            var machineLock = _machineLocks.GetOrAdd(machineName, _ => new SemaphoreSlim(1, 1));
            await machineLock.WaitAsync();
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var aiAgent = scope.ServiceProvider.GetRequiredService<IAiAgentService>();
                if (!aiAgent.IsConfigured) return;

                var chatService = scope.ServiceProvider.GetRequiredService<IChatService>();
                var history = await chatService.GetHistoryAsync(machineName, 12);

                // Nếu IT Admin vừa trả lời trong 2 phút gần nhất và nhân viên không gọi @AI thì nhường IT thật
                var lastAdminMsg = history.LastOrDefault(h => h.IsFromAdmin && !h.IsFromAi);
                bool explicitlyMentionedAi = message.Contains("@ai", StringComparison.OrdinalIgnoreCase);
                if (!explicitlyMentionedAi && lastAdminMsg != null && (DateTime.UtcNow - lastAdminMsg.SentAt).TotalMinutes < 2)
                {
                    return;
                }

                var aiReply = await aiAgent.ProcessClientChatAsync(machineName, userName, message, imageUrl, history);
                if (aiReply == null || string.IsNullOrWhiteSpace(aiReply.ReplyText)) return;

                var dispatcher = scope.ServiceProvider.GetRequiredService<ChatDispatchService>();
                await dispatcher.SendAndBroadcastAsync(
                    machineName,
                    "DeskPilot AI",
                    aiReply.ReplyText,
                    imageUrl: null,
                    isFromAdmin: true,
                    isFromAi: true,
                    suggestedCommand: aiReply.SuggestedCommand);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[AI L1 Chat] Không thể xử lý phản hồi AI cho máy {MachineName}", machineName);
            }
            finally
            {
                machineLock.Release();
            }
        }
    }
}
