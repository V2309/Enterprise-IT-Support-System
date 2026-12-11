using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Server.Services.Agent;
using Microsoft.Extensions.Logging;

namespace DeskPilot.Server.Services.AlertsSla
{
    public sealed record TicketTriageResult(
        TicketPriority Priority,
        TicketCategory Category,
        string Source);

    public interface ITicketTriageService
    {
        Task<TicketTriageResult> TriageAsync(string description, string? machineName = null, CancellationToken ct = default);
    }

    /// <summary>
    /// Phân loại Ticket tự động dạng Hybrid:
    /// 1. Rule từ khóa tiếng Việt (không dấu) & tiếng Anh chạy tức thì cho các lỗi phổ biến.
    /// 2. Chỉ gọi AI (Gemini + OpenAI fallback) khi mô tả mơ hồ không khớp rule rõ ràng.
    /// </summary>
    public class TicketTriageService : ITicketTriageService
    {
        private readonly GeminiHttpClient? _geminiClient;
        private readonly ILogger<TicketTriageService> _logger;

        private static readonly string[] PrinterKeywords =
        {
            "may in", "in an", "printer", "spooler", "ket giay", "ket may in",
            "muc in", "photocopy", "scan", "driver in", "khong in duoc"
        };

        private static readonly string[] NetworkKeywords =
        {
            "mat mang", "khong co mang", "wifi", "wi-fi", "internet", "vpn",
            "mang lan", "dns", "dia chi ip", "ethernet", "khong vao duoc mang",
            "mang cham", "rot mang", "khong ket noi mang", "mat ket noi"
        };

        private static readonly string[] HardwareKeywords =
        {
            "man hinh xanh", "bsod", "o cung", "o dia", "disk", "cpu", "ram",
            "khong len nguon", "khong len man hinh", "pin", "sac", "ban phim",
            "chuot", "nong may", "quat keu", "loa", "micro", "webcam", "camera",
            "may cham", "treo may", "do may", "usb", "hdmi", "phan cung",
            "bao hanh", "bao tri", "day o", "qua tai"
        };

        private static readonly string[] SoftwareKeywords =
        {
            "excel", "word", "powerpoint", "office", "outlook", "email", "mail",
            "teams", "zoom", "chrome", "edge", "trinh duyet", "phan mem",
            "cai dat", "update", "cap nhat", "mat khau", "password", "dang nhap",
            "login", "windows", "pdf", "loi app", "ung dung", "virus", "phan quyen",
            "tra thiet bi", "muon thiet bi"
        };

        private static readonly string[] CriticalKeywords =
        {
            "khan cap", "urgent", "server", "sap he thong", "toan cong ty",
            "khong khoi dong", "khong len nguon", "man hinh xanh", "bsod",
            "mat du lieu", "ransomware", "bi hack", "critical", "offline",
            "khong lam viec duoc", "chay no", "khoi boc"
        };

        private static readonly string[] HighKeywords =
        {
            "mat mang", "khong co mang", "khong in duoc", "ket may in", "spooler",
            "vpn", "qua han", "treo may", "do may", "khong dang nhap duoc",
            "loi nghiem trong", "day o", "qua tai", "cpu > 9", "disk > 9",
            "khong vao duoc"
        };

        private static readonly string[] LowKeywords =
        {
            "nhac bao tri", "bao hanh", "tu van", "hoi dap", "huong dan",
            "cai them", "de xuat", "nhac tra thiet bi", "sap den han"
        };

        public TicketTriageService(
            ILogger<TicketTriageService> logger,
            GeminiHttpClient? geminiClient = null)
        {
            _logger = logger;
            _geminiClient = geminiClient;
        }

        public async Task<TicketTriageResult> TriageAsync(string description, string? machineName = null, CancellationToken ct = default)
        {
            var normalized = RemoveDiacritics((description ?? string.Empty).ToLowerInvariant());

            var (ruleCategory, categoryMatched) = MatchCategoryByRule(normalized);
            var (rulePriority, priorityMatched) = MatchPriorityByRule(normalized);

            // Nếu đã khớp rõ ràng bằng rule (ít nhất Category khớp, hoặc cả 2 khớp) -> trả về ngay lập tức
            if (categoryMatched)
            {
                return new TicketTriageResult(rulePriority, ruleCategory, "Rule");
            }

            // Nếu mô tả quá mơ hồ không khớp rule -> thử AI fallback (bounded 8s, 0 retries, thinking=0)
            if (!string.IsNullOrWhiteSpace(description) && _geminiClient is { IsConfigured: true })
            {
                var aiResult = await TryTriageWithAiAsync(description, machineName, ct);
                if (aiResult != null)
                {
                    // Nếu rule priority đã nhận ra dấu hiệu khẩn cấp, ưu tiên không hạ thấp
                    var finalPriority = priorityMatched && rulePriority > aiResult.Priority
                        ? rulePriority
                        : aiResult.Priority;
                    return new TicketTriageResult(finalPriority, aiResult.Category, "AI");
                }
            }

            return new TicketTriageResult(rulePriority, ruleCategory, "Rule");
        }

        internal static (TicketCategory Category, bool Matched) MatchCategoryByRule(string normalizedText)
        {
            if (ContainsAny(normalizedText, PrinterKeywords)) return (TicketCategory.Printer, true);
            if (ContainsAny(normalizedText, NetworkKeywords)) return (TicketCategory.Network, true);
            if (ContainsAny(normalizedText, HardwareKeywords)) return (TicketCategory.Hardware, true);
            if (ContainsAny(normalizedText, SoftwareKeywords)) return (TicketCategory.Software, true);
            return (TicketCategory.Software, false);
        }

        internal static (TicketPriority Priority, bool Matched) MatchPriorityByRule(string normalizedText)
        {
            if (ContainsAny(normalizedText, CriticalKeywords)) return (TicketPriority.Critical, true);
            if (ContainsAny(normalizedText, HighKeywords)) return (TicketPriority.High, true);
            if (ContainsAny(normalizedText, LowKeywords)) return (TicketPriority.Low, true);
            return (TicketPriority.Medium, false);
        }

        private async Task<TicketTriageResult?> TryTriageWithAiAsync(string description, string? machineName, CancellationToken ct)
        {
            try
            {
                const string systemPrompt =
                    "Bạn là bộ phân loại IT Helpdesk. Phân loại mô tả sự cố thành đúng 1 JSON object không kèm markdown: " +
                    "{\"priority\":\"Critical|High|Medium|Low\",\"category\":\"Network|Printer|Hardware|Software\"}. " +
                    "Quy tắc: Critical=mất hoàn toàn khả năng làm việc/server/BSOD/bảo mật; High=mất mạng/không in được/treo máy/quá hạn; Medium=lỗi thông thường; Low=hỏi đáp/nhắc việc.";

                var userText = string.IsNullOrWhiteSpace(machineName)
                    ? $"Mô tả sự cố: {description}"
                    : $"Máy: {machineName}. Mô tả sự cố: {description}";

                var contents = new JsonArray
                {
                    new JsonObject
                    {
                        ["role"] = "user",
                        ["parts"] = new JsonArray { new JsonObject { ["text"] = userText } }
                    }
                };

                var call = await _geminiClient!.CallGeminiAsync(
                    systemPrompt,
                    contents,
                    new JsonArray(),
                    traceId: $"triage-{Guid.NewGuid():N}"[..16],
                    ct: ct,
                    thinkingBudgetOverride: 0,
                    attemptTimeoutOverrideSeconds: 8,
                    maxRetriesOverride: 0);

                if (!call.IsSuccess || call.Payload == null) return null;

                var text = call.Payload["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(text)) return null;

                return ParseAiJson(text);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "[Triage] AI fallback thất bại, dùng rule mặc định.");
                return null;
            }
        }

        public static TicketTriageResult? ParseAiJson(string rawText)
        {
            var start = rawText.IndexOf('{');
            var end = rawText.LastIndexOf('}');
            if (start < 0 || end <= start) return null;

            var json = rawText[start..(end + 1)];
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var pStr = root.TryGetProperty("priority", out var pEl) ? pEl.GetString() : null;
                var cStr = root.TryGetProperty("category", out var cEl) ? cEl.GetString() : null;

                if (!Enum.TryParse<TicketPriority>(pStr, true, out var priority))
                    priority = TicketPriority.Medium;
                if (!Enum.TryParse<TicketCategory>(cStr, true, out var category))
                    category = TicketCategory.Software;

                return new TicketTriageResult(priority, category, "AI");
            }
            catch
            {
                return null;
            }
        }

        private static bool ContainsAny(string text, string[] keywords) =>
            keywords.Any(k => text.Contains(k, StringComparison.Ordinal));

        internal static string RemoveDiacritics(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;
            var normalized = input.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            foreach (var c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
