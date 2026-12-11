using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Services.Knowledge;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace DeskPilot.Server.Services.Agent
{
    /// <summary>
    /// Feature #49 & #54: Admin AI Copilot for querying system/process state and proposing confirmed actions.
    /// </summary>
    public class AdminCopilotAgent
    {
        private readonly GeminiHttpClient _gemini;
        private readonly MachineStateCache _machineCache;
        private readonly ITicketService _ticketService;
        private readonly IActionLogService _actionLogService;
        private readonly IDeviceService _deviceService;
        private readonly IMaintenanceService _maintenanceService;
        private readonly GeminiOptions _options;
        private readonly ILogger<AdminCopilotAgent> _logger;
        private readonly IAiPersistenceService? _persistence;
        private readonly IKnowledgeBaseService? _knowledgeBase;

        public AdminCopilotAgent(
            GeminiHttpClient gemini,
            MachineStateCache machineCache,
            ITicketService ticketService,
            IActionLogService actionLogService,
            IDeviceService deviceService,
            IMaintenanceService maintenanceService,
            IOptions<GeminiOptions> options,
            ILogger<AdminCopilotAgent> logger,
            IAiPersistenceService? persistence = null,
            IKnowledgeBaseService? knowledgeBase = null)
        {
            _gemini = gemini;
            _machineCache = machineCache;
            _ticketService = ticketService;
            _actionLogService = actionLogService;
            _deviceService = deviceService;
            _maintenanceService = maintenanceService;
            _options = options.Value;
            _logger = logger;
            _persistence = persistence;
            _knowledgeBase = knowledgeBase;
        }

        public async Task<AdminAiQueryResponse> ProcessAdminCommandAsync(
            string prompt,
            string operatorName,
            CancellationToken ct = default)
        {
            if (!_gemini.IsConfigured)
            {
                return new AdminAiQueryResponse
                {
                    IsSuccess = false,
                    ErrorMessage = "Chưa cấu hình Gemini:ApiKey trên Server."
                };
            }

            var systemPrompt =
                $"Bạn là DeskPilot AI Copilot hỗ trợ IT Admin ({operatorName}) quản trị hệ thống máy trạm doanh nghiệp.\n" +
                "Hãy dùng các tool truy vấn (`get_machines`, `get_machine_processes`, `get_active_tickets`, `get_recent_action_logs`, `get_maintenance_schedules`, `get_devices`) để lấy dữ liệu thật trước khi trả lời.\n" +
                "Khi Admin hỏi máy nào đang chậm, ngốn RAM/CPU hoặc muốn kiểm tra ứng dụng đang chạy trên máy trạm, hãy gọi `get_machines` hoặc `get_machine_processes`.\n" +
                "Khi Admin yêu cầu thực hiện hành động thay đổi trạng thái (chạy lệnh từ xa `RestartSpooler` / `FlushDns` / `ClearTempFiles` / `ResetNetwork`, đóng tiến trình từ xa `propose_kill_process`, đóng ticket, tạo lịch bảo trì), LUÔN gọi các tool `propose_*` để tạo thẻ xác nhận cho Admin bấm duyệt.\n" +
                "Khi Admin dặn ghi nhớ kinh nghiệm hoặc lỗi đặc thù của một máy/phòng ban, hãy gọi `save_memory_note`.\n" +
                "Lưu ý: Nếu Admin nói chung chung như 'đóng 1 ticket' hoặc 'đóng ticket cũ nhất/mới nhất' mà chưa nêu ID, hãy gọi `get_active_tickets`, tự chọn 1 ticket phù hợp rồi gọi luôn `propose_resolve_ticket` để Admin bấm xác nhận.\n" +
                "Trả lời bằng tiếng Việt ngắn gọn, rõ ràng, trình bày dạng gạch đầu dòng dễ đọc.";

            if (_persistence != null)
            {
                try
                {
                    var memories = await _persistence.GetRelevantMemoriesAsync("all", 6, ct);
                    if (memories.Count > 0)
                    {
                        var memLines = string.Join("\n", memories.Select(m => $"- [{m.ScopeKey} | {m.Category}] {m.Content}"));
                        systemPrompt += $"\n\n[Bộ nhớ dài hạn gần đây]\n{memLines}";
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[AdminCopilotAgent] Không thể đọc Semantic Memory");
                }
            }

            var contents = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["parts"] = new JsonArray { new JsonObject { ["text"] = prompt } }
                }
            };

            var pendingActions = new List<AdminAiPendingAction>();
            var result = await GeminiToolLoop.RunAsync(
                _gemini,
                "AdminCopilotAgent",
                systemPrompt,
                contents,
                BuildTools(),
                maxTurns: 5,
                (fnName, args, token) => ExecuteAdminToolAsync(fnName, args, pendingActions, token),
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
                        AgentName = "AdminCopilotAgent",
                        Actor = operatorName,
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
                    _logger.LogWarning(ex, "[AdminCopilotAgent] Không thể lưu AI Trace {TraceId}", result.TraceId);
                }
            }

            if (!result.IsSuccess)
            {
                return new AdminAiQueryResponse
                {
                    IsSuccess = false,
                    ErrorMessage = result.ErrorMessage ?? "Không nhận được phản hồi từ Gemini API."
                };
            }

            if (pendingActions.Count > 0)
            {
                _logger.LogInformation(
                    "[AgentTrace:{TraceId}] event=approval_requested count={Count} operator={Operator}",
                    result.TraceId, pendingActions.Count, operatorName);
            }

            return new AdminAiQueryResponse
            {
                IsSuccess = true,
                Reply = result.MaxTurnsReached ? "Đã xử lý yêu cầu." : (result.Text ?? string.Empty),
                PendingActions = pendingActions
            };
        }

        private async Task<JsonNode> ExecuteAdminToolAsync(
            string fnName,
            JsonObject args,
            List<AdminAiPendingAction> pendingActions,
            CancellationToken ct)
        {
            switch (fnName)
            {
                case "get_machines":
                {
                    var all = _machineCache.GetAll().AsEnumerable();
                    if (args["only_online"]?.GetValue<bool>() == true)
                        all = all.Where(m => m.IsOnline);
                    if (args["min_cpu_percent"] != null && args["min_cpu_percent"]!.AsValue().TryGetValue<double>(out var minCpu))
                        all = all.Where(m => m.CpuUsagePercent >= minCpu);
                    if (args["min_ram_percent"] != null && args["min_ram_percent"]!.AsValue().TryGetValue<double>(out var minRam))
                        all = all.Where(m => m.RamUsagePercent >= minRam);
                    if (args["max_free_disk_gb"] != null && args["max_free_disk_gb"]!.AsValue().TryGetValue<double>(out var maxDisk))
                        all = all.Where(m => m.FreeDiskSpaceGB <= maxDisk);

                    var list = all.Select(m => new
                    {
                        m.MachineName,
                        m.UserName,
                        m.IsOnline,
                        Cpu = Math.Round(m.CpuUsagePercent, 1),
                        Ram = Math.Round(m.RamUsagePercent, 1),
                        FreeDiskGB = Math.Round(m.FreeDiskSpaceGB, 1),
                        m.SpoolerStatus,
                        TopProcesses = m.TopProcesses.Take(3).Select(p => new
                        {
                            p.Pid,
                            p.Name,
                            p.CpuPercent,
                            p.MemoryMB,
                            p.IsProtected
                        }).ToList()
                    }).ToList();

                    return new JsonObject { ["machines"] = JsonSerializer.SerializeToNode(list) };
                }

                case "get_machine_processes":
                {
                    var machineName = args["machine_name"]?.GetValue<string>()?.Trim() ?? string.Empty;
                    var machine = _machineCache.GetByName(machineName);
                    if (machine == null)
                    {
                        return new JsonObject { ["error"] = $"Không tìm thấy máy trạm '{machineName}'." };
                    }

                    return new JsonObject
                    {
                        ["machine_name"] = machine.MachineName,
                        ["is_online"] = machine.IsOnline,
                        ["cpu_percent"] = Math.Round(machine.CpuUsagePercent, 1),
                        ["ram_percent"] = Math.Round(machine.RamUsagePercent, 1),
                        ["processes"] = JsonSerializer.SerializeToNode(machine.TopProcesses)
                    };
                }

                case "get_active_tickets":
                {
                    var tickets = await _ticketService.GetActiveAsync();
                    return new JsonObject { ["tickets"] = JsonSerializer.SerializeToNode(tickets) };
                }

                case "get_recent_action_logs":
                {
                    int count = GeminiToolLoop.TryGetInt(args["count"], 15);
                    var logs = await _actionLogService.GetRecentAsync(Math.Clamp(count, 1, 50));
                    return new JsonObject { ["logs"] = JsonSerializer.SerializeToNode(logs) };
                }

                case "get_maintenance_schedules":
                {
                    bool? onlyOverdue = args["only_overdue"]?.GetValue<bool>() == true ? true : null;
                    var schedules = await _maintenanceService.GetAllAsync(isOverdue: onlyOverdue, ct: ct);
                    return new JsonObject { ["schedules"] = JsonSerializer.SerializeToNode(schedules) };
                }

                case "get_devices":
                {
                    var dept = args["department"]?.GetValue<string>();
                    var search = args["search"]?.GetValue<string>();
                    var devices = await _deviceService.GetAllAsync(department: dept, search: search, ct: ct);
                    return new JsonObject { ["devices"] = JsonSerializer.SerializeToNode(devices.Take(30)) };
                }

                case "propose_remote_command":
                {
                    var machines = args["machine_names"]?.AsArray()
                        .Select(x => x?.GetValue<string>())
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .Cast<string>()
                        .ToList() ?? new List<string>();
                    var cmd = RemoteCommands.Normalize(args["command_name"]?.GetValue<string>()) ?? RemoteCommands.FlushDns;
                    var reason = args["reason"]?.GetValue<string>() ?? string.Empty;

                    if (machines.Count > 0)
                    {
                        pendingActions.Add(new AdminAiPendingAction
                        {
                            ActionType = "ExecuteCommand",
                            Title = $"Chạy {RemoteCommands.GetDisplayName(cmd)} trên {string.Join(", ", machines)}",
                            Description = reason,
                            TargetMachines = machines,
                            TargetMachine = machines[0],
                            CommandName = cmd
                        });
                    }

                    return new JsonObject { ["status"] = "proposed_for_admin_confirmation", ["count"] = machines.Count };
                }

                case "propose_kill_process":
                {
                    var machineName = args["machine_name"]?.GetValue<string>()?.Trim() ?? string.Empty;
                    int pid = GeminiToolLoop.TryGetInt(args["pid"], 0);
                    var procName = args["process_name"]?.GetValue<string>()?.Trim() ?? string.Empty;
                    var reason = args["reason"]?.GetValue<string>() ?? string.Empty;

                    if (string.IsNullOrWhiteSpace(machineName) || pid <= 4 || string.IsNullOrWhiteSpace(procName))
                    {
                        return new JsonObject { ["error"] = "Thiếu machine_name, pid hoặc process_name hợp lệ." };
                    }

                    if (RemoteCommands.IsProtectedProcessName(procName))
                    {
                        return new JsonObject { ["error"] = $"Tiến trình '{procName}' thuộc danh sách bảo vệ hệ thống, không thể đóng từ xa." };
                    }

                    var cmd = RemoteCommands.Normalize(RemoteCommands.FormatKillProcess(pid, procName));
                    if (cmd == null)
                    {
                        return new JsonObject { ["error"] = "Tên tiến trình hoặc PID không hợp lệ." };
                    }

                    pendingActions.Add(new AdminAiPendingAction
                    {
                        ActionType = "ExecuteCommand",
                        Title = $"Đóng tiến trình {procName} (PID {pid}) trên {machineName}",
                        Description = reason,
                        TargetMachines = new List<string> { machineName },
                        TargetMachine = machineName,
                        CommandName = cmd
                    });

                    return new JsonObject { ["status"] = "proposed_for_admin_confirmation", ["command"] = cmd };
                }

                case "propose_resolve_ticket":
                {
                    int ticketId = GeminiToolLoop.TryGetInt(args["ticket_id"], 0);
                    var reason = args["reason"]?.ToString() ?? string.Empty;
                    if (ticketId > 0)
                    {
                        pendingActions.Add(new AdminAiPendingAction
                        {
                            ActionType = "ResolveTicket",
                            Title = $"Đóng Ticket #{ticketId}",
                            Description = reason,
                            TicketId = ticketId
                        });
                    }
                    return new JsonObject { ["status"] = "proposed_for_admin_confirmation", ["ticket_id"] = ticketId };
                }

                case "propose_create_maintenance":
                {
                    var title = args["title"]?.ToString() ?? "Bảo trì định kỳ";
                    var dept = args["department"]?.ToString();
                    var mType = args["maintenance_type"]?.ToString() ?? "FullInspection";
                    int days = GeminiToolLoop.TryGetInt(args["scheduled_days_from_now"], 1);
                    var assigned = args["assigned_to"]?.ToString() ?? "IT Support";

                    pendingActions.Add(new AdminAiPendingAction
                    {
                        ActionType = "CreateMaintenance",
                        Title = $"Tạo lịch bảo trì: {title}",
                        Description = $"Loại: {mType} • Phòng: {dept ?? "Chung"} • Sau {days} ngày",
                        MaintenanceTitle = title,
                        Department = dept,
                        MaintenanceType = mType,
                        ScheduledDaysFromNow = Math.Max(0, days),
                        AssignedTo = assigned
                    });

                    return new JsonObject { ["status"] = "proposed_for_admin_confirmation" };
                }

                case "save_memory_note":
                {
                    var scopeKey = args["scope_key"]?.ToString() ?? "global";
                    var category = args["category"]?.ToString() ?? "note";
                    var noteContent = args["content"]?.ToString() ?? string.Empty;
                    if (_persistence != null && !string.IsNullOrWhiteSpace(noteContent))
                    {
                        await _persistence.UpsertMemoryNoteAsync(scopeKey, category, noteContent, ct);
                        return new JsonObject { ["status"] = "saved", ["scope_key"] = scopeKey };
                    }
                    return new JsonObject { ["status"] = "skipped" };
                }

                case "search_knowledge_base":
                {
                    var q = args["query"]?.ToString() ?? string.Empty;
                    if (_knowledgeBase == null || string.IsNullOrWhiteSpace(q))
                    {
                        return new JsonObject { ["hits"] = new JsonArray() };
                    }
                    var rawHits = await _knowledgeBase.SearchAsync(q, topK: 4, minScore: 0.20, ct);
                    var hits = RagRelevance.FilterAndPruneHits(rawHits, maxCitations: 3, allowSingleDominantPruning: false);
                    return new JsonObject { ["hits"] = JsonSerializer.SerializeToNode(hits) };
                }

                default:
                    return new JsonObject { ["error"] = $"Unknown tool {fnName}" };
            }
        }

        private static JsonArray BuildTools() => new()
        {
            new JsonObject
            {
                ["functionDeclarations"] = new JsonArray
                {
                    GeminiToolLoop.BuildToolSchema("get_machines", "Lấy danh sách máy trạm và thông số CPU/RAM/Disk/Online kèm Top 3 tiến trình.",
                        new JsonObject
                        {
                            ["only_online"] = new JsonObject { ["type"] = "BOOLEAN", ["description"] = "Chỉ lọc máy đang online" },
                            ["min_cpu_percent"] = new JsonObject { ["type"] = "NUMBER", ["description"] = "Lọc máy có CPU >= giá trị này" },
                            ["min_ram_percent"] = new JsonObject { ["type"] = "NUMBER", ["description"] = "Lọc máy có RAM >= giá trị này" },
                            ["max_free_disk_gb"] = new JsonObject { ["type"] = "NUMBER", ["description"] = "Lọc máy có dung lượng trống ổ C <= GB này" }
                        }),
                    GeminiToolLoop.BuildToolSchema("get_machine_processes", "Lấy chi tiết danh sách Top tiến trình (PID, tên ứng dụng, tiêu đề cửa sổ, CPU%, RAM MB) đang chạy trên một máy trạm cụ thể.",
                        new JsonObject
                        {
                            ["machine_name"] = new JsonObject { ["type"] = "STRING", ["description"] = "Tên máy trạm (ví dụ PC-KT-001)" }
                        },
                        new[] { "machine_name" }),
                    GeminiToolLoop.BuildToolSchema("get_active_tickets", "Lấy danh sách các Ticket sự cố đang mở.", new JsonObject()),
                    GeminiToolLoop.BuildToolSchema("get_recent_action_logs", "Lấy nhật ký các lệnh đã thực thi gần nhất.",
                        new JsonObject
                        {
                            ["count"] = new JsonObject { ["type"] = "INTEGER", ["description"] = "Số lượng bản ghi (mặc định 15)" }
                        }),
                    GeminiToolLoop.BuildToolSchema("get_maintenance_schedules", "Lấy danh sách lịch bảo trì định kỳ.",
                        new JsonObject
                        {
                            ["only_overdue"] = new JsonObject { ["type"] = "BOOLEAN", ["description"] = "Chỉ lấy các lịch quá hạn" }
                        }),
                    GeminiToolLoop.BuildToolSchema("get_devices", "Tìm kiếm danh mục thiết bị CNTT.",
                        new JsonObject
                        {
                            ["department"] = new JsonObject { ["type"] = "STRING", ["description"] = "Tên phòng ban" },
                            ["search"] = new JsonObject { ["type"] = "STRING", ["description"] = "Từ khóa tìm kiếm" }
                        }),
                    GeminiToolLoop.BuildToolSchema("propose_remote_command", "Đề xuất chạy lệnh hệ thống từ xa (RestartSpooler, FlushDns, ClearTempFiles, ResetNetwork) xuống một hoặc nhiều máy trạm để Admin xác nhận.",
                        new JsonObject
                        {
                            ["machine_names"] = new JsonObject
                            {
                                ["type"] = "ARRAY",
                                ["items"] = new JsonObject { ["type"] = "STRING" },
                                ["description"] = "Danh sách tên máy đích"
                            },
                            ["command_name"] = new JsonObject
                            {
                                ["type"] = "STRING",
                                ["enum"] = new JsonArray
                                {
                                    RemoteCommands.RestartSpooler,
                                    RemoteCommands.FlushDns,
                                    RemoteCommands.ClearTempFiles,
                                    RemoteCommands.ResetNetwork
                                }
                            },
                            ["reason"] = new JsonObject { ["type"] = "STRING" }
                        },
                        new[] { "machine_names", "command_name", "reason" }),
                    GeminiToolLoop.BuildToolSchema("propose_kill_process", "Đề xuất đóng một tiến trình ứng dụng cụ thể từ xa theo PID trên máy trạm để Admin bấm xác nhận.",
                        new JsonObject
                        {
                            ["machine_name"] = new JsonObject { ["type"] = "STRING", ["description"] = "Tên máy đích" },
                            ["pid"] = new JsonObject { ["type"] = "INTEGER", ["description"] = "PID của tiến trình" },
                            ["process_name"] = new JsonObject { ["type"] = "STRING", ["description"] = "Tên tiến trình tương ứng" },
                            ["reason"] = new JsonObject { ["type"] = "STRING", ["description"] = "Lý do cần đóng tiến trình" }
                        },
                        new[] { "machine_name", "pid", "process_name", "reason" }),
                    GeminiToolLoop.BuildToolSchema("propose_resolve_ticket", "Đề xuất đóng (resolve) một Ticket đang mở để Admin xác nhận.",
                        new JsonObject
                        {
                            ["ticket_id"] = new JsonObject { ["type"] = "INTEGER" },
                            ["reason"] = new JsonObject { ["type"] = "STRING" }
                        },
                        new[] { "ticket_id", "reason" }),
                    GeminiToolLoop.BuildToolSchema("propose_create_maintenance", "Đề xuất tạo lịch bảo trì mới để Admin xác nhận.",
                        new JsonObject
                        {
                            ["title"] = new JsonObject { ["type"] = "STRING" },
                            ["department"] = new JsonObject { ["type"] = "STRING" },
                            ["maintenance_type"] = new JsonObject
                            {
                                ["type"] = "STRING",
                                ["enum"] = new JsonArray { "Cleaning", "SoftwareUpdate", "AntivirusScan", "BackupCheck", "NetworkCheck", "FullInspection" }
                            },
                            ["scheduled_days_from_now"] = new JsonObject { ["type"] = "INTEGER" },
                            ["assigned_to"] = new JsonObject { ["type"] = "STRING" }
                        },
                        new[] { "title", "maintenance_type" }),
                    GeminiToolLoop.BuildToolSchema("save_memory_note", "Lưu ghi chú kinh nghiệm xử lý sự cố dài hạn theo tên máy hoặc global.",
                        new JsonObject
                        {
                            ["scope_key"] = new JsonObject { ["type"] = "STRING", ["description"] = "Tên máy (vd PC-01) hoặc 'global'" },
                            ["category"] = new JsonObject { ["type"] = "STRING", ["description"] = "recurring_issue | resolution | note" },
                            ["content"] = new JsonObject { ["type"] = "STRING", ["description"] = "Nội dung ghi chú ngắn gọn" }
                        },
                        new[] { "scope_key", "content" }),
                    GeminiToolLoop.BuildToolSchema("search_knowledge_base", "Tra cứu Kho Kiến thức IT nội bộ (SOP/FAQ — Hybrid RAG) theo từ khóa hoặc câu hỏi.",
                        new JsonObject
                        {
                            ["query"] = new JsonObject { ["type"] = "STRING", ["description"] = "Câu hỏi hoặc từ khóa cần tra cứu trong sổ tay IT nội bộ" }
                        },
                        new[] { "query" })
                }
            }
        };
    }
}
