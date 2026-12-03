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
        public string MatchMode { get; set; } = "Keyword";

        public string ScorePercentDisplay => $"{Math.Round(Score * 100)}%";

        public string CleanSnippet
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Snippet)) return string.Empty;
                var text = Snippet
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

    public class KnowledgeAskRequest
    {
        public string Query { get; set; } = string.Empty;
        public int TopK { get; set; } = 3;
    }

    public class KnowledgeAskResponseDto
    {
        public string Answer { get; set; } = string.Empty;
        public string ModelUsed { get; set; } = string.Empty;
        public long LatencyMs { get; set; }
        public System.Collections.Generic.List<KnowledgeSearchHitDto> Citations { get; set; } = new();
        public System.Collections.Generic.List<string> PipelineLogs { get; set; } = new();
    }
}
