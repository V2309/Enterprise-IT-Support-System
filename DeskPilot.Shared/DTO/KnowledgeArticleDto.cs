using System;

namespace DeskPilot.Shared.DTO
{
    public class KnowledgeArticleDto
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Category { get; set; } = "General";
        public string Tags { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string Author { get; set; } = "IT Admin";
        public bool IsActive { get; set; } = true;
        public int ChunkCount { get; set; }
        public bool HasEmbeddings { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public string CategoryDisplay => Category switch
        {
            "Network" => "Mạng & VPN",
            "Printer" => "Máy in",
            "Software" => "Phần mềm",
            "Hardware" => "Phần cứng",
            "Security" => "Bảo mật",
            "Policy" => "Quy định IT",
            _ => "Chung"
        };

        public string StatusDisplay => IsActive ? "Đang áp dụng" : "Tạm ẩn";

        public string EmbeddingBadgeText => HasEmbeddings
            ? $"Vector ({ChunkCount} đoạn)"
            : $"Từ khóa ({ChunkCount} đoạn)";

        public string UpdatedAtDisplay
        {
            get
            {
                var local = UpdatedAt.Kind == DateTimeKind.Utc ? UpdatedAt.ToLocalTime() : UpdatedAt;
                return local.ToString("dd/MM/yyyy HH:mm");
            }
        }

        public string ContentPreview
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Content)) return string.Empty;
                var singleLine = Content.Replace("\r", " ").Replace("\n", " ").Trim();
                return singleLine.Length > 140 ? singleLine[..140] + "…" : singleLine;
            }
        }
    }

    public class KnowledgeArticleUpsertRequest
    {
        public string Title { get; set; } = string.Empty;
        public string Category { get; set; } = "General";
        public string Tags { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public string Author { get; set; } = "IT Admin";
        public bool IsActive { get; set; } = true;
    }

    public class KnowledgeSearchHitDto
    {
        public Guid ArticleId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Snippet { get; set; } = string.Empty;
        public double Score { get; set; }
        public int ChunkIndex { get; set; }
        public string MatchMode { get; set; } = "Keyword";
        public string? SourceUrl { get; set; }

        public string ScorePercentDisplay => $"{Math.Round(Score * 100)}%";

        public string CleanSnippet
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Snippet)) return string.Empty;
                var raw = Snippet.TrimStart();
                if (raw.StartsWith("[Mục:", StringComparison.Ordinal))
                {
                    int closeIdx = raw.IndexOf(']');
                    if (closeIdx > 0 && closeIdx + 1 < raw.Length)
                    {
                        raw = raw[(closeIdx + 1)..].TrimStart();
                    }
                }
                var text = raw
                    .Replace("### ", "")
                    .Replace("## ", "")
                    .Replace("# ", "")
                    .Replace("**", "")
                    .Replace("`", "")
                    .Replace("\r\n", " ")
                    .Replace("\n", " ")
                    .Trim();
                while (text.Contains("  ")) text = text.Replace("  ", " ");
                return text.Length > 210 ? text[..210].TrimEnd() + "…" : text;
            }
        }
    }

    public class KnowledgeChatTurnDto
    {
        public string Role { get; set; } = "user";
        public string Content { get; set; } = string.Empty;
    }

    public class KnowledgeAskRequest
    {
        public string Query { get; set; } = string.Empty;
        public int TopK { get; set; } = 3;
        public System.Collections.Generic.List<KnowledgeChatTurnDto>? History { get; set; }
    }

    public class KnowledgeAskResponseDto
    {
        public string Answer { get; set; } = string.Empty;
        public string ModelUsed { get; set; } = string.Empty;
        public string PipelineMode { get; set; } = "Internal RAG";
        public long LatencyMs { get; set; }
        public System.Collections.Generic.List<KnowledgeSearchHitDto> Citations { get; set; } = new();
        public System.Collections.Generic.List<string> PipelineLogs { get; set; } = new();
    }

    /// <summary>
    /// Sự kiện SSE từ POST /api/knowledge/ask/stream:
    /// - Type = "delta": Delta chứa mẩu văn bản mới từ LLM
    /// - Type = "done": Response chứa kết quả đầy đủ (Answer, Citations, PipelineLogs, ModelUsed, LatencyMs)
    /// - Type = "error": Error chứa thông báo lỗi
    /// </summary>
    public class KnowledgeAskStreamEventDto
    {
        public string Type { get; set; } = "delta";
        public string? Delta { get; set; }
        public KnowledgeAskResponseDto? Response { get; set; }
        public string? Error { get; set; }
    }
}
