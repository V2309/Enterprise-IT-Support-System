using System;
using System.Collections.Generic;
using System.Text;

namespace DeskPilot.Shared.Formatting;

public enum MarkdownBlockKind
{
    Blank,
    Heading,
    Bullet,
    NumberedItem,
    CodeBlock,
    Quote,
    HorizontalRule,
    Paragraph
}

public enum MarkdownInlineKind
{
    Text,
    Bold,
    Code
}

public sealed record MarkdownInlineSpan(MarkdownInlineKind Kind, string Text);

public sealed record MarkdownBlock(
    MarkdownBlockKind Kind,
    IReadOnlyList<MarkdownInlineSpan> Inlines,
    int HeadingLevel = 0,
    int ItemNumber = 0,
    string? CodeLanguage = null,
    string? RawText = null);

/// <summary>
/// Framework-agnostic lightweight Markdown parser for AI chat/copilot responses
/// (headings, bullet lists, numbered steps 1. 2. 3., fenced ```code blocks```, > callouts, --- rules, **bold**, and `inline code`).
/// </summary>
public static class SimpleMarkdownParser
{
    public static IReadOnlyList<MarkdownBlock> Parse(string? markdown)
    {
        var blocks = new List<MarkdownBlock>();
        var lines = (markdown ?? string.Empty).Replace("\r\n", "\n").Split('\n');

        bool inCodeFence = false;
        string codeLang = string.Empty;
        var codeBuf = new StringBuilder();

        for (int idx = 0; idx < lines.Length; idx++)
        {
            var rawLine = lines[idx];
            var trimmed = rawLine.Trim();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                if (!inCodeFence)
                {
                    inCodeFence = true;
                    codeLang = trimmed.Substring(3).Trim();
                    codeBuf.Clear();
                }
                else
                {
                    inCodeFence = false;
                    var code = codeBuf.ToString().TrimEnd('\r', '\n');
                    blocks.Add(new MarkdownBlock(
                        MarkdownBlockKind.CodeBlock,
                        Array.Empty<MarkdownInlineSpan>(),
                        CodeLanguage: string.IsNullOrWhiteSpace(codeLang) ? null : codeLang,
                        RawText: code));
                    codeLang = string.Empty;
                    codeBuf.Clear();
                }
                continue;
            }

            if (inCodeFence)
            {
                if (codeBuf.Length > 0) codeBuf.Append('\n');
                codeBuf.Append(rawLine);
                continue;
            }

            if (string.IsNullOrEmpty(trimmed))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Blank, Array.Empty<MarkdownInlineSpan>()));
                continue;
            }

            if (trimmed is "---" or "***" or "___")
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.HorizontalRule, Array.Empty<MarkdownInlineSpan>()));
                continue;
            }

            if (trimmed.StartsWith("#### ", StringComparison.Ordinal))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, ParseInlines(trimmed.TrimStart('#', ' ')), HeadingLevel: 3));
                continue;
            }
            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, ParseInlines(trimmed.TrimStart('#', ' ')), HeadingLevel: 3));
                continue;
            }
            if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, ParseInlines(trimmed.TrimStart('#', ' ')), HeadingLevel: 2));
                continue;
            }
            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, ParseInlines(trimmed.TrimStart('#', ' ')), HeadingLevel: 1));
                continue;
            }

            if (trimmed.StartsWith("> ", StringComparison.Ordinal) || trimmed == ">")
            {
                var quoteBody = trimmed.Length > 1 ? trimmed.Substring(1).TrimStart() : string.Empty;
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Quote, ParseInlines(quoteBody)));
                continue;
            }

            if (trimmed.StartsWith("* ", StringComparison.Ordinal) ||
                trimmed.StartsWith("- ", StringComparison.Ordinal) ||
                trimmed.StartsWith("• ", StringComparison.Ordinal))
            {
                var itemText = trimmed.Substring(2).TrimStart();
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Bullet, ParseInlines(itemText)));
                continue;
            }

            if (TryParseNumberedPrefix(trimmed, out int stepNumber, out string stepBody))
            {
                blocks.Add(new MarkdownBlock(
                    MarkdownBlockKind.NumberedItem,
                    ParseInlines(stepBody),
                    ItemNumber: stepNumber));
                continue;
            }

            blocks.Add(new MarkdownBlock(MarkdownBlockKind.Paragraph, ParseInlines(trimmed)));
        }

        // Unclosed code fence (common mid-stream while SSE is still arriving) -> render gracefully as live code block
        if (inCodeFence && codeBuf.Length > 0)
        {
            blocks.Add(new MarkdownBlock(
                MarkdownBlockKind.CodeBlock,
                Array.Empty<MarkdownInlineSpan>(),
                CodeLanguage: string.IsNullOrWhiteSpace(codeLang) ? null : codeLang,
                RawText: codeBuf.ToString().TrimEnd('\r', '\n')));
        }

        return blocks;
    }

    private static bool TryParseNumberedPrefix(string line, out int number, out string rest)
    {
        number = 0;
        rest = string.Empty;

        int dotPos = -1;
        for (int i = 0; i < Math.Min(line.Length, 5); i++)
        {
            char ch = line[i];
            if (char.IsDigit(ch)) continue;
            if ((ch == '.' || ch == ')') && i > 0 && i + 1 < line.Length && line[i + 1] == ' ')
            {
                dotPos = i;
            }
            break;
        }

        if (dotPos <= 0) return false;
        if (!int.TryParse(line.AsSpan(0, dotPos), out number)) return false;

        rest = line.Substring(dotPos + 2).TrimStart();
        return rest.Length > 0;
    }

    public static IReadOnlyList<MarkdownInlineSpan> ParseInlines(string? text)
    {
        var spans = new List<MarkdownInlineSpan>();
        if (string.IsNullOrEmpty(text)) return spans;

        int i = 0;
        while (i < text.Length)
        {
            int nextBold = text.IndexOf("**", i, StringComparison.Ordinal);
            int nextCode = text.IndexOf('`', i);

            int nextMarker = -1;
            bool isBold = false;
            if (nextBold >= 0 && (nextCode < 0 || nextBold <= nextCode))
            {
                nextMarker = nextBold;
                isBold = true;
            }
            else if (nextCode >= 0)
            {
                nextMarker = nextCode;
            }

            if (nextMarker < 0)
            {
                spans.Add(new MarkdownInlineSpan(MarkdownInlineKind.Text, text.Substring(i)));
                break;
            }

            if (nextMarker > i)
            {
                spans.Add(new MarkdownInlineSpan(MarkdownInlineKind.Text, text.Substring(i, nextMarker - i)));
            }

            if (isBold)
            {
                int close = text.IndexOf("**", nextMarker + 2, StringComparison.Ordinal);
                if (close < 0)
                {
                    spans.Add(new MarkdownInlineSpan(MarkdownInlineKind.Text, text.Substring(nextMarker)));
                    break;
                }

                spans.Add(new MarkdownInlineSpan(
                    MarkdownInlineKind.Bold,
                    text.Substring(nextMarker + 2, close - (nextMarker + 2))));
                i = close + 2;
            }
            else
            {
                int close = text.IndexOf('`', nextMarker + 1);
                if (close < 0)
                {
                    spans.Add(new MarkdownInlineSpan(MarkdownInlineKind.Text, text.Substring(nextMarker)));
                    break;
                }

                spans.Add(new MarkdownInlineSpan(
                    MarkdownInlineKind.Code,
                    text.Substring(nextMarker + 1, close - (nextMarker + 1))));
                i = close + 1;
            }
        }

        return spans;
    }
}
