using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.Mvc;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/ai")]
    public class AiAgentController : ControllerBase
    {
        private readonly IAiAgentService _aiAgent;
        private readonly IAiPersistenceService _persistence;

        public AiAgentController(IAiAgentService aiAgent, IAiPersistenceService persistence)
        {
            _aiAgent = aiAgent;
            _persistence = persistence;
        }

        [HttpPost("admin-command")]
        public async Task<ActionResult<AdminAiQueryResponse>> AdminCommand(
            [FromBody] AdminAiQueryRequest request,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(request?.Prompt))
            {
                return BadRequest(new AdminAiQueryResponse
                {
                    IsSuccess = false,
                    ErrorMessage = "Vui lòng nhập yêu cầu."
                });
            }

            var operatorName = Request.Headers[HubHeaders.OperatorName].ToString();
            if (string.IsNullOrWhiteSpace(operatorName)) operatorName = "IT Admin";

            try
            {
                var result = await _aiAgent.ProcessAdminCommandAsync(request.Prompt.Trim(), operatorName, ct);
                return Ok(result);
            }
            catch (System.Exception ex)
            {
                return Ok(new AdminAiQueryResponse
                {
                    IsSuccess = false,
                    ErrorMessage = $"Lỗi xử lý AI: {ex.Message}"
                });
            }
        }

        [HttpPost("execute-action")]
        public async Task<ActionResult<AdminAiExecuteActionResult>> ExecuteAction(
            [FromBody] AdminAiPendingAction action,
            CancellationToken ct)
        {
            if (action == null || string.IsNullOrWhiteSpace(action.ActionType))
            {
                return BadRequest(new AdminAiExecuteActionResult
                {
                    IsSuccess = false,
                    Message = "Thiếu thông tin hành động."
                });
            }

            var operatorName = Request.Headers[HubHeaders.OperatorName].ToString();
            if (string.IsNullOrWhiteSpace(operatorName)) operatorName = "IT Admin";

            try
            {
                var result = await _aiAgent.ExecutePendingActionAsync(action, operatorName, ct);
                return Ok(result);
            }
            catch (System.Exception ex)
            {
                return Ok(new AdminAiExecuteActionResult
                {
                    IsSuccess = false,
                    Message = $"Lỗi thực thi: {ex.Message}"
                });
            }
        }

        [HttpGet("traces")]
        public async Task<ActionResult<List<AiAgentTraceDto>>> GetTraces(
            [FromQuery] int count = 30,
            CancellationToken ct = default)
        {
            var traces = await _persistence.GetRecentTracesAsync(count, ct);
            return Ok(traces);
        }

        [HttpGet("memories")]
        public async Task<ActionResult<List<AiMemoryNoteDto>>> GetMemories(
            [FromQuery] string scopeKey = "all",
            [FromQuery] int limit = 10,
            CancellationToken ct = default)
        {
            var memories = await _persistence.GetRelevantMemoriesAsync(scopeKey, limit, ct);
            return Ok(memories);
        }
    }
}
