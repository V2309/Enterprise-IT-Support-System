using System;
using System.Collections.Generic;

namespace DeskPilot.Shared.Formatting;

public enum MarkdownBlockKind
{
    Blank,
    Heading,
    Bullet,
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
    int HeadingLevel = 0);

/// <summary>
/// Framework-agnostic lightweight Markdown parser for AI chat/copilot responses
/// (headings, bullet lists, paragraphs, **bold**, and `inline code`).
/// </summary>
public static class SimpleMarkdownParser
{
    public static IReadOnlyList<MarkdownBlock> Parse(string? markdown)
    {
        var blocks = new List<MarkdownBlock>();
        var lines = (markdown ?? string.Empty).Replace("\r\n", "\n").Split('\n');

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Blank, Array.Empty<MarkdownInlineSpan>()));
                continue;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, ParseInlines(line.TrimStart('#', ' ')), 3));
                continue;
            }
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, ParseInlines(line.TrimStart('#', ' ')), 2));
                continue;
            }
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Heading, ParseInlines(line.TrimStart('#', ' ')), 1));
                continue;
            }

            if (line.StartsWith("* ", StringComparison.Ordinal) ||
                line.StartsWith("- ", StringComparison.Ordinal) ||
                line.StartsWith("• ", StringComparison.Ordinal))
            {
                var itemText = line.Substring(2).TrimStart();
                blocks.Add(new MarkdownBlock(MarkdownBlockKind.Bullet, ParseInlines(itemText)));
                continue;
            }

            blocks.Add(new MarkdownBlock(MarkdownBlockKind.Paragraph, ParseInlines(line)));
        }

        return blocks;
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
