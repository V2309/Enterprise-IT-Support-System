using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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

        public static List<string> Tokenize(string? input)
        {
            var clean = RemoveDiacritics(input);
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
            }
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
