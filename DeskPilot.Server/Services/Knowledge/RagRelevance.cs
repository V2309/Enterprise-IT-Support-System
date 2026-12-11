using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Knowledge
{
    /// <summary>
    /// Bộ lọc độ liên quan, phân loại ý định (xã giao / thông số nội bộ nhạy cảm) và cắt tỉa ngữ cảnh dùng chung
    /// cho mọi nơi tiêu thụ kết quả RAG (AskAsync, AskStreamAsync, ClientSupportAgent, AdminCopilotAgent, eval).
    /// </summary>
    public static class RagRelevance
    {
        public const double MinVectorOnlyScore = 0.45;
        public const double MinHybridOrKeywordScore = 0.28;

        private static readonly HashSet<string> CasualExactPhrases = new(StringComparer.Ordinal)
        {
            "hi", "hello", "hey", "helo", "alo", "yo",
            "chao", "xin chao", "chao ban", "chao em", "chao anh", "chao chi", "chao ad", "chao admin", "chao bot", "chao ai",
            "chao buoi sang", "chao buoi chieu", "chao buoi toi",
            "good morning", "good afternoon", "good evening",
            "ban la", "ban la ai", "ban la gi", "ban ten gi", "ban ten la gi", "may la ai", "bot la ai", "ai day", "ai vay",
            "who are you", "what are you", "what is your name",
            "ban lam duoc gi", "ban co the lam gi", "ban giup duoc gi", "ban ho tro gi", "ban co chuc nang gi",
            "what can you do", "help", "gioi thieu ve ban", "gioi thieu ban than",
            "cam on", "cam on ban", "cam on nhieu", "cam on nhe", "cam on nha", "thank", "thanks", "thank you", "tks", "ty",
            "ok", "oke", "okay", "okie", "duoc roi", "hieu roi", "tot lam", "tuyet voi", "hay qua",
            "bye", "goodbye", "tam biet", "hen gap lai", "test", "ping"
        };

        private static readonly string[] CasualPrefixes =
        {
            "xin chao ", "chao ban ", "chao bot ", "chao ai ",
            "ban la ai", "ban ten ", "ban lam duoc ", "ban co the lam ",
            "cam on ", "thank you", "thanks ", "tam biet "
        };

        // Nhóm dấu hiệu câu hỏi đang hỏi về tài sản / mật khẩu / cấu hình RIÊNG của công ty — tuyệt đối không đẩy ra Web Search (Tavily)
        private static readonly string[] InternalCompanyAnchors =
        {
            "cong ty", "noi bo", "deskpilot", "phong hop", "phong ke toan", "phong kinh doanh",
            "phong it", "tang 1", "tang 2", "tang 3", "tang 4", "tang 5", "van phong",
            "wifi khach", "wi fi khach", "may le", "o dia chung", "muon thiet bi", "muon laptop"
        };

        private static readonly string[] SecretOrInternalConfigTerms =
        {
            "mat khau", "pass ", "password", "mk ", "ip may in", "dia chi ip", "remote gateway",
            "cong vpn", "port vpn", "tai khoan ad"
        };

        public static bool IsRelevantHit(KnowledgeSearchHitDto hit)
        {
            if (string.Equals(hit.MatchMode, "Vector", StringComparison.OrdinalIgnoreCase))
            {
                return hit.Score >= MinVectorOnlyScore;
            }
            return hit.Score >= MinHybridOrKeywordScore;
        }

        public static bool IsCasualQuery(string? query)
        {
            var normalized = NormalizeForIntent(query);
            if (string.IsNullOrEmpty(normalized) || normalized.Length > 48)
            {
                return false;
            }

            if (CasualExactPhrases.Contains(normalized))
            {
                return true;
            }

            var wordCount = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            if (wordCount <= 5)
            {
                foreach (var prefix in CasualPrefixes)
                {
                    if (normalized.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Phát hiện câu hỏi hỏi thông số/mật khẩu/quy trình riêng của nội bộ công ty.
        /// Nếu kho SOP nội bộ không có bài khớp thì KHÔNG gửi ra Tavily Web Search (vừa chống lộ truy vấn nội bộ,
        /// vừa tiết kiệm credit Tavily + token vì Google/Web bên ngoài chắc chắn không biết mật khẩu/IP nội bộ công ty).
        /// </summary>
        public static bool IsInternalCompanySpecificQuery(string? query)
        {
            var norm = NormalizeForIntent(query);
            if (string.IsNullOrEmpty(norm)) return false;

            var padded = $" {norm} ";
            foreach (var anchor in InternalCompanyAnchors)
            {
                if (norm.Contains(anchor, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            foreach (var term in SecretOrInternalConfigTerms)
            {
                if (padded.Contains(term, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Lọc kết quả đạt ngưỡng + Adaptive Pruning: nếu tài liệu #1 vượt trội (>= 0.60 và bỏ xa #2 >= 0.12)
        /// thì chỉ giữ đúng tài liệu #1 để tiết kiệm 50–65% input tokens cho LLM.
        /// </summary>
        public static List<KnowledgeSearchHitDto> FilterAndPruneHits(
            IReadOnlyList<KnowledgeSearchHitDto> rawHits,
            int maxCitations = 3,
            bool allowSingleDominantPruning = true)
        {
            var relevant = rawHits.Where(IsRelevantHit).ToList();
            if (relevant.Count == 0) return relevant;

            double topScore = relevant[0].Score;
            if (allowSingleDominantPruning &&
                relevant.Count > 1 &&
                topScore >= 0.60 &&
                (topScore - relevant[1].Score) >= 0.12)
            {
                return new List<KnowledgeSearchHitDto> { relevant[0] };
            }

            return relevant
                .Where((h, idx) => idx == 0 || h.Score >= Math.Max(0.34, topScore - 0.14))
                .Take(Math.Max(1, maxCitations))
                .ToList();
        }

        /// <summary>
        /// Đóng gói khối ngữ cảnh gọn gàng dưới trần ký tự cho các Agent (vd: ClientSupportAgent trần ~1500 ký tự).
        /// </summary>
        public static string BuildCompactAgentContext(
            IReadOnlyList<KnowledgeSearchHitDto> prunedHits,
            int maxTotalChars = 1500,
            int primaryMaxChars = 900,
            int secondaryMaxChars = 450)
        {
            if (prunedHits.Count == 0 || maxTotalChars <= 0) return string.Empty;

            var blocks = new List<string>(prunedHits.Count);
            int remaining = maxTotalChars;

            for (int i = 0; i < prunedHits.Count; i++)
            {
                if (remaining < 160) break;
                var h = prunedHits[i];
                int cap = Math.Min(remaining, i == 0 ? primaryMaxChars : secondaryMaxChars);
                var snippet = h.Snippet.Length > cap
                    ? h.Snippet[..cap].TrimEnd() + "…"
                    : h.Snippet;

                blocks.Add($"### Tài liệu #{i + 1}: {h.Title} (Danh mục: {h.Category}, Độ khớp: {h.ScorePercentDisplay})\n{snippet}");
                remaining -= snippet.Length;
            }

            return string.Join("\n\n", blocks);
        }

        public static string NormalizeForIntent(string? input)
        {
            var ascii = TextChunker.RemoveDiacritics(input);
            if (string.IsNullOrEmpty(ascii)) return string.Empty;

            var sb = new StringBuilder(ascii.Length);
            bool prevSpace = true;
            foreach (var ch in ascii)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(ch);
                    prevSpace = false;
                }
                else if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            return sb.ToString().Trim();
        }
    }
}
