using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace DeskPilot.Server.Services.Knowledge
{
    /// <summary>
    /// Deterministic text chunker, Vietnamese accent-insensitive tokenizer,
    /// and vector/keyword scoring primitives for DeskPilot Hybrid RAG.
    /// </summary>
    public static class TextChunker
    {
        private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
        {
            "la", "va", "cua", "cho", "co", "khong", "duoc", "bi", "tai", "trong", "khi", "den",
            "voi", "cac", "nhung", "mot", "nay", "kia", "do", "thi", "ma", "de", "nhu", "the", "nao",
            "toi", "minh", "ban", "giup", "sao", "vay", "nha", "nhe", "a", "an", "to", "on", "of", "for", "is", "are"
        };

        /// <summary>
        /// Từ đồng nghĩa &amp; viết tắt IT phổ biến khi nhân viên gõ tiếng Việt/Anh lẫn lộn.
        /// Khi xuất hiện key, bổ sung thêm các token chuẩn hóa để BM25 khớp được tài liệu SOP chính thức.
        /// </summary>
        private static readonly Dictionary<string, string[]> ItSynonymExpansions = new(StringComparer.Ordinal)
        {
            ["pass"] = new[] { "mat", "khau" },
            ["password"] = new[] { "mat", "khau" },
            ["mk"] = new[] { "mat", "khau" },
            ["win10"] = new[] { "windows", "10" },
            ["win11"] = new[] { "windows", "11" },
            ["win"] = new[] { "windows" },
            ["printer"] = new[] { "may", "in" }
        };

        public static List<string> Chunk(string content, int maxChars = 650, int overlapChars = 100)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(content)) return result;

            var normalized = content.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            if (normalized.Length <= maxChars)
            {
                result.Add(normalized);
                return result;
            }

            var paragraphs = normalized
                .Split(new[] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .ToList();

            var buffer = new StringBuilder();
            foreach (var para in paragraphs)
            {
                if (para.Length > maxChars)
                {
                    FlushBuffer(buffer, result);
                    SplitLargeBlock(para, maxChars, overlapChars, result);
                    continue;
                }

                if (buffer.Length > 0 && buffer.Length + 2 + para.Length > maxChars)
                {
                    var prev = buffer.ToString();
                    result.Add(prev);
                    buffer.Clear();

                    // Carry short overlap tail snapped to a word/line boundary so chunks never start mid-word
                    if (overlapChars > 0 && prev.Length > overlapChars)
                    {
                        int tailStart = prev.Length - overlapChars;
                        int boundaryIdx = prev.IndexOfAny(new[] { '\n', ' ' }, tailStart);
                        if (boundaryIdx >= 0 && boundaryIdx + 1 < prev.Length)
                        {
                            tailStart = boundaryIdx + 1;
                        }
                        var tail = prev[tailStart..].TrimStart();
                        if (tail.Length > 0)
                        {
                            buffer.Append(tail).Append("\n\n");
                        }
                    }
                }

                if (buffer.Length > 0 && !buffer.ToString().EndsWith("\n\n", StringComparison.Ordinal))
                {
                    buffer.Append("\n\n");
                }
                buffer.Append(para);
            }

            FlushBuffer(buffer, result);
            return result;
        }

        /// <summary>
        /// Chia đoạn thông minh giữ nguyên ngữ cảnh tiêu đề Markdown (# / ## / ###) cho tài liệu dài.
        /// Các đoạn nằm sâu ở giữa hoặc cuối file vẫn mang nhãn [Mục: ...] để Vector Search &amp; AI không mất ngữ cảnh.
        /// </summary>
        public static List<string> ChunkWithHeadings(string content, int maxChars = 650, int overlapChars = 100)
        {
            var rawChunks = Chunk(content, maxChars, overlapChars);
            if (rawChunks.Count <= 1) return rawChunks;

            var normalized = content.Replace("\r\n", "\n").Replace('\r', '\n');
            var headingsByLine = ExtractHeadingTimeline(normalized);
            if (headingsByLine.Count == 0) return rawChunks;

            var enriched = new List<string>(rawChunks.Count);
            int searchFrom = 0;

            foreach (var chunk in rawChunks)
            {
                var firstLine = chunk.Split('\n', 2)[0].Trim();
                int pos = normalized.IndexOf(firstLine, searchFrom, StringComparison.Ordinal);
                if (pos < 0)
                {
                    pos = normalized.IndexOf(firstLine, StringComparison.Ordinal);
                }
                if (pos >= 0)
                {
                    searchFrom = pos;
                }

                if (firstLine.StartsWith('#'))
                {
                    enriched.Add(chunk);
                    continue;
                }

                string? activeBreadcrumb = null;
                foreach (var (charOffset, breadcrumb) in headingsByLine)
                {
                    if (pos >= 0 && charOffset <= pos)
                    {
                        activeBreadcrumb = breadcrumb;
                    }
                    else if (pos >= 0 && charOffset > pos)
                    {
                        break;
                    }
                }

                if (!string.IsNullOrWhiteSpace(activeBreadcrumb))
                {
                    enriched.Add($"[Mục: {activeBreadcrumb}]\n{chunk}");
                }
                else
                {
                    enriched.Add(chunk);
                }
            }

            return enriched;
        }

        private static List<(int Offset, string Breadcrumb)> ExtractHeadingTimeline(string normalized)
        {
            var timeline = new List<(int Offset, string Breadcrumb)>();
            string? h1 = null, h2 = null, h3 = null;
            int offset = 0;

            foreach (var rawLine in normalized.Split('\n'))
            {
                var line = rawLine.Trim();
                if (line.StartsWith("### ", StringComparison.Ordinal))
                {
                    h3 = line[4..].Trim();
                    timeline.Add((offset, BuildBreadcrumb(h1, h2, h3)));
                }
                else if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    h2 = line[3..].Trim();
                    h3 = null;
                    timeline.Add((offset, BuildBreadcrumb(h1, h2, null)));
                }
                else if (line.StartsWith("# ", StringComparison.Ordinal))
                {
                    h1 = line[2..].Trim();
                    h2 = null;
                    h3 = null;
                    timeline.Add((offset, BuildBreadcrumb(h1, null, null)));
                }

                offset += rawLine.Length + 1;
            }

            return timeline;
        }

        private static string BuildBreadcrumb(string? h1, string? h2, string? h3)
        {
            var parts = new List<string>(3);
            if (!string.IsNullOrWhiteSpace(h1)) parts.Add(h1);
            if (!string.IsNullOrWhiteSpace(h2) && !string.Equals(h2, h1, StringComparison.OrdinalIgnoreCase)) parts.Add(h2);
            if (!string.IsNullOrWhiteSpace(h3) && !string.Equals(h3, h2, StringComparison.OrdinalIgnoreCase)) parts.Add(h3);
            return string.Join(" > ", parts);
        }

        private static void FlushBuffer(StringBuilder buffer, List<string> result)
        {
            var text = buffer.ToString().Trim();
            if (text.Length > 0) result.Add(text);
            buffer.Clear();
        }

        private static void SplitLargeBlock(string block, int maxChars, int overlapChars, List<string> result)
        {
            int step = Math.Max(100, maxChars - overlapChars);
            int start = 0;
            while (start < block.Length)
            {
                int len = Math.Min(maxChars, block.Length - start);
                var slice = block.Substring(start, len).Trim();
                if (slice.Length > 0) result.Add(slice);
                if (start + len >= block.Length) break;
                start += step;
            }
        }

        public static string RemoveDiacritics(string? input)
        {
            if (string.IsNullOrWhiteSpace(input)) return string.Empty;

            var replaced = input
                .Replace('đ', 'd')
                .Replace('Đ', 'D')
                .Normalize(NormalizationForm.FormD);

            var sb = new StringBuilder(replaced.Length);
            foreach (var ch in replaced)
            {
                var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
                if (cat != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        private static string NormalizeDomainCompounds(string clean)
        {
            if (clean.Length == 0) return clean;
            // Hợp nhất các thuật ngữ IT có dấu gạch ngang thành dạng viết liền thống nhất (vd: "wi-fi" == "wifi", "e-mail" == "email")
            return clean
                .Replace("wi-fi", "wifi", StringComparison.Ordinal)
                .Replace("wi fi", "wifi", StringComparison.Ordinal)
                .Replace("e-mail", "email", StringComparison.Ordinal);
        }

        public static List<string> Tokenize(string? input)
        {
            var clean = NormalizeDomainCompounds(RemoveDiacritics(input));
            if (clean.Length == 0) return new List<string>();

            var tokens = new List<string>();
            var current = new StringBuilder();

            foreach (var ch in clean)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    current.Append(ch);
                }
                else if (current.Length > 0)
                {
                    AddToken(current, tokens);
                }
            }
            if (current.Length > 0) AddToken(current, tokens);

            return tokens.Distinct(StringComparer.Ordinal).ToList();
        }

        private static void AddToken(StringBuilder current, List<string> tokens)
        {
            var word = current.ToString();
            current.Clear();
            if (word.Length >= 2 && !StopWords.Contains(word))
            {
                tokens.Add(word);
                if (ItSynonymExpansions.TryGetValue(word, out var extras))
                {
                    foreach (var ex in extras)
                    {
                        tokens.Add(ex);
                    }
                }
            }
        }

        public static (Dictionary<string, int> Frequencies, int TotalTokens) TokenizeWithFrequencies(string? input)
        {
            var freqs = new Dictionary<string, int>(StringComparer.Ordinal);
            var clean = NormalizeDomainCompounds(RemoveDiacritics(input));
            if (clean.Length == 0) return (freqs, 0);

            int total = 0;
            var current = new StringBuilder();

            void RecordWord(string w)
            {
                total++;
                freqs[w] = freqs.TryGetValue(w, out int c) ? c + 1 : 1;
            }

            void FlushWord()
            {
                if (current.Length == 0) return;
                var word = current.ToString();
                current.Clear();
                if (word.Length >= 2 && !StopWords.Contains(word))
                {
                    RecordWord(word);
                    if (ItSynonymExpansions.TryGetValue(word, out var extras))
                    {
                        foreach (var ex in extras)
                        {
                            RecordWord(ex);
                        }
                    }
                }
            }

            foreach (var ch in clean)
            {
                if (char.IsLetterOrDigit(ch))
                {
                    current.Append(ch);
                }
                else
                {
                    FlushWord();
                }
            }
            FlushWord();

            return (freqs, total);
        }

        public static float[]? NormalizeL2(float[]? vector)
        {
            if (vector == null || vector.Length == 0) return null;

            float normSq = VectorDot(vector, vector);
            if (normSq <= 1e-12f) return null;

            float invNorm = 1.0f / MathF.Sqrt(normSq);
            var normalized = new float[vector.Length];
            for (int i = 0; i < vector.Length; i++)
            {
                normalized[i] = vector[i] * invNorm;
            }
            return normalized;
        }

        public static double ComputeNormalizedDotProduct(ReadOnlySpan<float> normalizedA, ReadOnlySpan<float> normalizedB)
        {
            if (normalizedA.Length == 0 || normalizedA.Length != normalizedB.Length) return 0.0;
            float dot = VectorDot(normalizedA, normalizedB);
            return Math.Clamp((double)dot, 0.0, 1.0);
        }

        private static float VectorDot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
        {
            int i = 0;
            float sum = 0f;
            int width = Vector<float>.Count;

            if (Vector.IsHardwareAccelerated && a.Length >= width)
            {
                var acc = Vector<float>.Zero;
                int limit = a.Length - width;
                for (; i <= limit; i += width)
                {
                    var va = new Vector<float>(a.Slice(i, width));
                    var vb = new Vector<float>(b.Slice(i, width));
                    acc += va * vb;
                }
                sum = Vector.Dot(acc, Vector<float>.One);
            }

            for (; i < a.Length; i++)
            {
                sum += a[i] * b[i];
            }

            return sum;
        }

        public static double ComputeCosineSimilarity(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
        {
            if (a.Length == 0 || a.Length != b.Length) return 0.0;

            double dot = 0, normA = 0, normB = 0;
            for (int i = 0; i < a.Length; i++)
            {
                dot += a[i] * b[i];
                normA += a[i] * a[i];
                normB += b[i] * b[i];
            }

            double denom = Math.Sqrt(normA) * Math.Sqrt(normB);
            if (denom <= 1e-12) return 0.0;
            return Math.Clamp(dot / denom, 0.0, 1.0);
        }

        public static double ComputeKeywordScore(
            IReadOnlyList<string> queryTokens,
            string normalizedQuery,
            string title,
            string tags,
            string chunkContent)
        {
            if (queryTokens.Count == 0) return 0.0;

            var normTitle = RemoveDiacritics(title);
            var normBody = RemoveDiacritics(chunkContent);

            var titleTagTokens = new HashSet<string>(Tokenize($"{title} {tags}"), StringComparer.Ordinal);
            var bodyTokens = new HashSet<string>(Tokenize(chunkContent), StringComparer.Ordinal);

            int bodyMatches = 0;
            int titleTagMatches = 0;

            foreach (var token in queryTokens)
            {
                bool inTitleOrTag = titleTagTokens.Contains(token);
                bool inBody = bodyTokens.Contains(token);

                if (inTitleOrTag) titleTagMatches++;
                if (inBody || inTitleOrTag) bodyMatches++;
            }

            double coverage = (double)bodyMatches / queryTokens.Count;
            double titleBoost = ((double)titleTagMatches / queryTokens.Count) * 0.25;
            double phraseBonus = normalizedQuery.Length >= 4 &&
                (normTitle.Contains(normalizedQuery, StringComparison.Ordinal) || normBody.Contains(normalizedQuery, StringComparison.Ordinal))
                ? 0.20
                : 0.0;

            return Math.Clamp(coverage * 0.75 + titleBoost + phraseBonus, 0.0, 1.0);
        }
    }
}
