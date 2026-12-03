using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Agent
{
    /// <summary>
    /// Facade implementing IAiAgentService by delegating to specialized Gemini agent components.
    /// </summary>
    public class GeminiAiAgentService : IAiAgentService
    {
        private readonly GeminiHttpClient _gemini;
        private readonly ClientSupportAgent _clientAgent;
        private readonly AdminCopilotAgent _adminAgent;
        private readonly AdminActionDispatcher _actionDispatcher;

        public GeminiAiAgentService(
            GeminiHttpClient gemini,
            ClientSupportAgent clientAgent,
            AdminCopilotAgent adminAgent,
            AdminActionDispatcher actionDispatcher)
        {
            _gemini = gemini;
            _clientAgent = clientAgent;
            _adminAgent = adminAgent;
            _actionDispatcher = actionDispatcher;
        }

        public bool IsConfigured => _gemini.IsConfigured;

        public Task<ClientAiReply?> ProcessClientChatAsync(
            string machineName,
            string userName,
            string message,
            string? imageUrl,
            List<ChatMessageDto> recentHistory,
            CancellationToken ct = default)
            => _clientAgent.ProcessClientChatAsync(machineName, userName, message, imageUrl, recentHistory, ct);

        public Task<AdminAiQueryResponse> ProcessAdminCommandAsync(
            string prompt,
            string operatorName,
            CancellationToken ct = default)
            => _adminAgent.ProcessAdminCommandAsync(prompt, operatorName, ct);

        public Task<AdminAiExecuteActionResult> ExecutePendingActionAsync(
            AdminAiPendingAction action,
            string operatorName,
            CancellationToken ct = default)
            => _actionDispatcher.ExecutePendingActionAsync(action, operatorName, ct);
    }
}
