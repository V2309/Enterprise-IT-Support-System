using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Hubs;
using DeskPilot.Server.Services.Knowledge;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskPilot.Server.Services.Agent
{
    /// <summary>
    /// Feature #48 & #54: Client L1 AI Support Agent (telemetry + top process diagnostics, runbook suggestion, ticket escalation).
    /// </summary>
    public class ClientSupportAgent
    {
        private readonly GeminiHttpClient _gemini;
        private readonly MachineStateCache _machineCache;
        private readonly ITicketService _ticketService;
        private readonly IHubContext<SupportHub> _hubContext;
        private readonly GeminiOptions _options;
        private readonly ILogger<ClientSupportAgent> _logger;
        private readonly IAiPersistenceService? _persistence;
        private readonly IKnowledgeBaseService? _knowledgeBase;

        public ClientSupportAgent(
            GeminiHttpClient gemini,
            MachineStateCache machineCache,
            ITicketService ticketService,
            IHubContext<SupportHub> hubContext,
            IOptions<GeminiOptions> options,
            ILogger<ClientSupportAgent> logger,
            IAiPersistenceService? persistence = null,
            IKnowledgeBaseService? knowledgeBase = null)
        {
            _gemini = gemini;
            _machineCache = machineCache;
            _ticketService = ticketService;
            _hubContext = hubContext;
            _options = options.Value;
            _logger = logger;
            _persistence = persistence;
            _knowledgeBase = knowledgeBase;
        }

        public async Task<ClientAiReply?> ProcessClientChatAsync(
            string machineName,
            string userName,
            string message,
            string? imageUrl,
            List<ChatMessageDto> recentHistory,
            CancellationToken ct = default)
        {
            if (!_gemini.IsConfigured) return null;

            var statusSnapshot = _machineCache.GetByName(machineName);
            var systemPrompt = BuildSystemPrompt(machineName, userName, statusSnapshot);
            if (_persistence != null)
            {
                try
                {
                    var memories = await _persistence.GetRelevantMemoriesAsync(machineName, 5, ct);
                    if (memories.Count > 0)
                    {
                        var memLines = string.Join("\n", memories.Select(m => $"- [{m.Category}] {m.Content}"));
                        systemPrompt += $"\n\n[Kinh nghiệm / sự cố đã ghi nhận trước đây cho {machineName}]\n{memLines}";
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[ClientSupportAgent] Không thể đọc Semantic Memory cho {Machine}", machineName);
                }
            }

            if (_knowledgeBase != null && !string.IsNullOrWhiteSpace(message) && !RagRelevance.IsCasualQuery(message))
            {
                try
                {
                    var rawHits = await _knowledgeBase.SearchAsync(message, topK: 3, minScore: 0.22, ct);
                    var prunedHits = RagRelevance.FilterAndPruneHits(rawHits, maxCitations: 2, allowSingleDominantPruning: true);
                    if (prunedHits.Count > 0)
                    {
                        var ragBlocks = RagRelevance.BuildCompactAgentContext(prunedHits, maxTotalChars: 1500);
                        systemPrompt +=
                            "\n\n[Tài liệu hướng dẫn nội bộ công ty (IT Knowledge Base — RAG)]\n" +
                            "HÃY ƯU TIÊN trả lời theo đúng hướng dẫn/thông số trong các tài liệu nội bộ dưới đây nếu liên quan trực tiếp tới câu hỏi của nhân viên, và ghi rõ nguồn trích dẫn (ví dụ: 'Theo tài liệu ...'). Không bịa thêm thông số ngoài tài liệu.\n\n" +
                            ragBlocks;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[ClientSupportAgent] Không thể truy xuất Knowledge Base RAG cho {Machine}", machineName);
                }
            }

            var contents = await BuildContentsAsync(message, imageUrl, recentHistory, ct);
            var tools = BuildTools();

            string? suggestedCommand = null;
            bool escalated = false;

            var result = await GeminiToolLoop.RunAsync(
                _gemini,
                "ClientSupportAgent",
                systemPrompt,
                contents,
                tools,
                maxTurns: 3,
                async (fnName, args, token) =>
                {
                    if (fnName == "suggest_runbook")
                    {
                        var cmd = RemoteCommands.Normalize(args["command_name"]?.GetValue<string>());
                        if (cmd != null)
                        {
                            suggestedCommand = cmd;
                            if (_persistence != null)
                            {
                                await _persistence.UpsertMemoryNoteAsync(machineName, "resolution", $"Đã đề xuất lệnh {cmd} khi người dùng báo: {message}", token);
                            }
                            return new JsonObject { ["status"] = "suggested", ["command"] = cmd };
                        }
                        return new JsonObject { ["status"] = "invalid_command" };
                    }

                    if (fnName == "suggest_kill_process")
                    {
                        int pid = GeminiToolLoop.TryGetInt(args["pid"], 0);
                        var procName = args["process_name"]?.GetValue<string>()?.Trim();

                        if (pid <= 4 || string.IsNullOrWhiteSpace(procName) || RemoteCommands.IsProtectedProcessName(procName))
                        {
                            return new JsonObject
                            {
                                ["status"] = "rejected",
                                ["reason"] = "Tiến trình hệ thống hoặc PID không hợp lệ, không được phép đề xuất đóng."
                            };
                        }

                        var rawCmd = RemoteCommands.FormatKillProcess(pid, procName);
                        var normalized = RemoteCommands.Normalize(rawCmd);
                        if (normalized == null)
                        {
                            return new JsonObject { ["status"] = "invalid_command" };
                        }

                        suggestedCommand = normalized;
                        if (_persistence != null)
                        {
                            await _persistence.UpsertMemoryNoteAsync(machineName, "resolution", $"Đã đề xuất đóng tiến trình {procName} (PID {pid}) khi người dùng báo: {message}", token);
                        }
                        return new JsonObject { ["status"] = "suggested", ["command"] = normalized };
                    }

                    if (fnName == "escalate_to_ticket")
                    {
                        if (escalated)
                        {
                            return new JsonObject { ["status"] = "already_escalated" };
                        }

                        var title = args["title"]?.GetValue<string>() ?? "Yêu cầu hỗ trợ từ AI Chat";
                        var summary = args["summary"]?.GetValue<string>() ?? message;
                        var ticket = await _ticketService.CreateAsync(machineName, userName, $"[AI Escalation - {title}] {summary}");
                        await _hubContext.Clients.Group(SupportHub.AdminsGroup).SendAsync("ReceiveNewTicket", ticket, token);
                        escalated = true;
                        if (_persistence != null)
                        {
                            await _persistence.UpsertMemoryNoteAsync(machineName, "recurring_issue", $"Ticket #{ticket.Id}: {title} - {summary}", token);
                        }
                        return new JsonObject { ["status"] = "ticket_created", ["ticket_id"] = ticket.Id };
                    }

                    return new JsonObject { ["error"] = "unknown_function" };
                },
                logger: _logger,
                maxDurationSeconds: _options.MaxLoopDurationSeconds,
                maxRepeatedFailures: _options.MaxRepeatedToolFailures,
                ct: ct,
                maxTotalTokens: _options.MaxTotalTokensPerRun);

            if (_persistence != null)
            {
                try
                {
                    await _persistence.SaveTraceAsync(new AiAgentTraceDto
                    {
                        TraceId = result.TraceId,
                        AgentName = "ClientSupportAgent",
                        Actor = machineName,
                        ModelUsed = string.IsNullOrWhiteSpace(result.ModelUsed) ? _options.Model : result.ModelUsed,
                        PromptTokens = result.TotalPromptTokens,
                        OutputTokens = result.TotalOutputTokens,
                        LatencyMs = result.TotalLatencyMs,
                        ToolCallsCount = result.ToolCallsCount,
                        IsSuccess = result.IsSuccess,
                        ErrorMessage = result.ErrorMessage,
                        CreatedAt = DateTime.UtcNow
                    }, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[ClientSupportAgent] Không thể lưu AI Trace {TraceId}", result.TraceId);
                }
            }

            if (!result.IsSuccess || string.IsNullOrWhiteSpace(result.Text)) return null;
            return new ClientAiReply(result.Text, suggestedCommand, escalated);
        }

        private static string BuildSystemPrompt(string machineName, string userName, MachineStatusDto? status)
        {
            string telemetryContext;
            if (status != null)
            {
                telemetryContext =
                    $"Thông số máy trạm hiện tại ({machineName}, user: {userName}): " +
                    $"Online={status.IsOnline}, CPU={status.CpuUsagePercent:0.#}%, " +
                    $"RAM={status.RamUsagePercent:0.#}% ({status.UsedRamGB:0.0}/{status.TotalRamGB:0.0} GB), " +
                    $"Disk={status.DiskUsagePercent:0.#}% (trống {status.FreeDiskSpaceGB:0.0} GB), " +
                    $"PrintSpooler={status.SpoolerStatus}.";

                if (status.TopProcesses is { Count: > 0 })
                {
                    var procSummary = string.Join("; ", status.TopProcesses.Take(6).Select(p =>
                        $"{p.Name} (PID {p.Pid}, CPU {p.CpuPercent:0.#}%, RAM {p.MemoryMB:0.#} MB{(p.IsProtected ? ", Hệ thống" : "")})"));
                    telemetryContext += $"\nTop tiến trình đang tiêu thụ tài nguyên: {procSummary}.";
                }
            }
            else
            {
                telemetryContext = $"Máy trạm: {machineName}, user: {userName} (chưa có telemetry mới nhất).";
            }

            return
                "Bạn là DeskPilot AI — Trợ lý Hỗ trợ Kỹ thuật IT cấp độ 1 (L1 Helpdesk) cho nhân viên doanh nghiệp.\n" +
                $"{telemetryContext}\n" +
                "Nhiệm vụ:\n" +
                "1. Trả lời bằng tiếng Việt tự nhiên, ngắn gọn, rõ ràng, dễ hiểu với nhân viên văn phòng.\n" +
                "2. Dựa vào thông số máy, danh sách tiến trình thật và ảnh chụp màn hình (nếu có) để chỉ rõ nguyên nhân (ví dụ nêu tên ứng dụng đang ngốn RAM/CPU).\n" +
                "3. Nếu lỗi liên quan đến máy in -> gọi `suggest_runbook` với command_name='RestartSpooler'.\n" +
                "4. Nếu lỗi mạng nhẹ/DNS -> gọi `suggest_runbook` với command_name='FlushDns'; nếu mất kết nối nội bộ/chập chờn sâu hơn -> command_name='ResetNetwork'.\n" +
                "5. Nếu ổ đĩa C đầy hoặc máy chậm do nhiều file rác -> gọi `suggest_runbook` với command_name='ClearTempFiles'.\n" +
                "6. Nếu máy đơ/lag do một ứng dụng người dùng cụ thể (KHÔNG phải Hệ thống) chiếm quá nhiều CPU/RAM hoặc bị treo -> có thể gọi `suggest_kill_process` kèm đúng PID và tên tiến trình để hiện nút cho nhân viên tự bấm đóng (nhắc nhân viên lưu tài liệu trước khi bấm).\n" +
                "7. Nếu là lỗi phần cứng, cài phần mềm, xin quyền, hoặc nhân viên báo đã thử tự sửa nhưng vẫn lỗi -> gọi `escalate_to_ticket` để chuyển IT Admin.\n" +
                "8. Không bịa thông số; chỉ dùng dữ liệu thật được cung cấp.";
        }

        private async Task<JsonArray> BuildContentsAsync(
            string message,
            string? imageUrl,
            List<ChatMessageDto> recentHistory,
            CancellationToken ct)
        {
            var contents = new JsonArray();
            var historySlice = recentHistory.TakeLast(6).ToList();
            foreach (var h in historySlice)
            {
                var role = (h.IsFromAdmin || h.IsFromAi) ? "model" : "user";
                var text = string.IsNullOrWhiteSpace(h.Message) ? "[Hình ảnh]" : h.Message;
                contents.Add(new JsonObject
                {
                    ["role"] = role,
                    ["parts"] = new JsonArray { new JsonObject { ["text"] = text } }
                });
            }

            var last = historySlice.LastOrDefault();
            var userParts = new JsonArray();
            if (!string.IsNullOrWhiteSpace(message))
                userParts.Add(new JsonObject { ["text"] = message });

            if (!string.IsNullOrWhiteSpace(imageUrl))
            {
                var inlineImg = await _gemini.TryDownloadImageAsInlineDataAsync(imageUrl, ct);
                if (inlineImg != null)
                {
                    userParts.Add(new JsonObject { ["inline_data"] = inlineImg });
                }
            }

            if (last == null || last.IsFromAdmin || last.IsFromAi || last.Message != message)
            {
                if (userParts.Count == 0)
                    userParts.Add(new JsonObject { ["text"] = "Hãy kiểm tra giúp tôi hình ảnh này." });

                contents.Add(new JsonObject
                {
                    ["role"] = "user",
                    ["parts"] = userParts
                });
            }
            else if (userParts.Count > 0 && contents.Count > 0)
            {
                contents[^1]!["parts"] = userParts;
            }

            return contents;
        }

        private static JsonArray BuildTools() => new()
        {
            new JsonObject
            {
                ["functionDeclarations"] = new JsonArray
                {
                    GeminiToolLoop.BuildToolSchema(
                        "suggest_runbook",
                        "Đề xuất nhân viên bấm chạy kịch bản sửa lỗi hệ thống ngay trên máy trạm.",
                        new JsonObject
                        {
                            ["command_name"] = new JsonObject
                            {
                                ["type"] = "STRING",
                                ["enum"] = new JsonArray
                                {
                                    RemoteCommands.RestartSpooler,
                                    RemoteCommands.FlushDns,
                                    RemoteCommands.ClearTempFiles,
                                    RemoteCommands.ResetNetwork
                                },
                                ["description"] = "RestartSpooler (máy in), FlushDns (DNS), ClearTempFiles (dọn file tạm %TEMP%), ResetNetwork (làm mới kết nối mạng)"
                            },
                            ["reason"] = new JsonObject
                            {
                                ["type"] = "STRING",
                                ["description"] = "Lý do ngắn gọn đề xuất lệnh này"
                            }
                        },
                        new[] { "command_name", "reason" }),
                    GeminiToolLoop.BuildToolSchema(
                        "suggest_kill_process",
                        "Đề xuất nhân viên bấm đóng một ứng dụng đang bị treo hoặc ngốn quá nhiều CPU/RAM (chỉ dùng cho ứng dụng người dùng, không dùng cho tiến trình hệ thống).",
                        new JsonObject
                        {
                            ["pid"] = new JsonObject { ["type"] = "INTEGER", ["description"] = "PID thật từ danh sách Top tiến trình" },
                            ["process_name"] = new JsonObject { ["type"] = "STRING", ["description"] = "Tên tiến trình tương ứng với PID" },
                            ["reason"] = new JsonObject { ["type"] = "STRING", ["description"] = "Lý do đề xuất đóng ứng dụng này" }
                        },
                        new[] { "pid", "process_name", "reason" }),
                    GeminiToolLoop.BuildToolSchema(
                        "escalate_to_ticket",
                        "Tạo Ticket chính thức gửi đội ngũ IT Admin thật khi lỗi cần kỹ thuật viên can thiệp.",
                        new JsonObject
                        {
                            ["title"] = new JsonObject { ["type"] = "STRING", ["description"] = "Tiêu đề ngắn của sự cố" },
                            ["summary"] = new JsonObject { ["type"] = "STRING", ["description"] = "Tóm tắt triệu chứng và thông số liên quan" }
                        },
                        new[] { "title", "summary" })
                }
            }
        };
    }
}
