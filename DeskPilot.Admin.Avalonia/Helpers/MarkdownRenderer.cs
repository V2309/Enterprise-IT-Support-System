using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using DeskPilot.Shared.Formatting;

namespace DeskPilot.Admin.Avalonia.Helpers;

/// <summary>
/// Editorial-grade Avalonia renderer for <see cref="SimpleMarkdownParser"/> blocks:
/// numbered step badges, tinted inline-code pills, dark fenced code blocks with 1-click Copy,
/// callout blockquotes, headings, and crisp typography.
/// </summary>
public static class MarkdownRenderer
{
    private static readonly IBrush HeadingBrush = Brush.Parse("#0F172A");
    private static readonly IBrush ParagraphBrush = Brush.Parse("#1F2937");
    private static readonly IBrush BulletDotBrush = Brush.Parse("#4F46E5");
    private static readonly IBrush BulletTextBrush = Brush.Parse("#1E293B");

    // Inline code pill (`192.168.10.55`, `ipconfig /flushdns`, `Welcome@2026`)
    private static readonly IBrush InlineCodeBg = Brush.Parse("#EEF2FF");
    private static readonly IBrush InlineCodeFg = Brush.Parse("#4338CA");

    // Numbered step badge
    private static readonly IBrush StepBadgeBg = Brush.Parse("#EEF2FF");
    private static readonly IBrush StepBadgeBorder = Brush.Parse("#C7D2FE");
    private static readonly IBrush StepBadgeFg = Brush.Parse("#4338CA");

    // Dark fenced code block
    private static readonly IBrush CodeCardBg = Brush.Parse("#0F172A");
    private static readonly IBrush CodeHeaderBg = Brush.Parse("#1E293B");
    private static readonly IBrush CodeBorderBrush = Brush.Parse("#334155");
    private static readonly IBrush CodeTextBrush = Brush.Parse("#F8FAFC");
    private static readonly IBrush CodeLangBrush = Brush.Parse("#94A3B8");
    private static readonly IBrush CodeCopySuccess = Brush.Parse("#34D399");

    // Callout / blockquote
    private static readonly IBrush QuoteBg = Brush.Parse("#F8FAFC");
    private static readonly IBrush QuoteAccent = Brush.Parse("#4F46E5");
    private static readonly IBrush QuoteBorder = Brush.Parse("#E2E8F0");
    private static readonly IBrush QuoteFg = Brush.Parse("#334155");

    private static readonly IBrush RuleBrush = Brush.Parse("#EAECF0");
    private static readonly FontFamily CodeFont = new("Cascadia Code, Consolas, Courier New, monospace");

    public static StackPanel BuildPanel(
        string? markdown,
        double baseFontSize = 13.5,
        Func<string, Task>? copyCallback = null)
    {
        double lineHeight = Math.Round(baseFontSize * 1.62);
        var panel = new StackPanel { Spacing = 6 };
        bool lastWasBlank = false;

        foreach (var block in SimpleMarkdownParser.Parse(markdown))
        {
            if (block.Kind == MarkdownBlockKind.Blank)
            {
                if (!lastWasBlank && panel.Children.Count > 0)
                {
                    panel.Children.Add(new Border { Height = 3 });
                    lastWasBlank = true;
                }
                continue;
            }
            lastWasBlank = false;

            switch (block.Kind)
            {
                case MarkdownBlockKind.Heading:
                    panel.Children.Add(BuildHeading(block, baseFontSize));
                    break;

                case MarkdownBlockKind.NumberedItem:
                    panel.Children.Add(BuildNumberedRow(block.ItemNumber, block.Inlines, baseFontSize, lineHeight));
                    break;

                case MarkdownBlockKind.Bullet:
                    panel.Children.Add(BuildBulletRow(block.Inlines, baseFontSize, lineHeight));
                    break;

                case MarkdownBlockKind.CodeBlock:
                    panel.Children.Add(BuildCodeBlock(block.CodeLanguage, block.RawText ?? string.Empty, baseFontSize, copyCallback));
                    break;

                case MarkdownBlockKind.Quote:
                    panel.Children.Add(BuildQuoteCallout(block.Inlines, baseFontSize, lineHeight));
                    break;

                case MarkdownBlockKind.HorizontalRule:
                    panel.Children.Add(new Border
                    {
                        Height = 1,
                        Background = RuleBrush,
                        Margin = new Thickness(0, 6, 0, 6)
                    });
                    break;

                default:
                    var paragraph = new TextBlock
                    {
                        FontSize = baseFontSize,
                        LineHeight = lineHeight,
                        Foreground = ParagraphBrush,
                        TextWrapping = TextWrapping.Wrap
                    };
                    AppendRuns(paragraph.Inlines, block.Inlines);
                    panel.Children.Add(paragraph);
                    break;
            }
        }

        return panel;
    }

    private static Control BuildHeading(MarkdownBlock block, double baseFontSize)
    {
        double size = block.HeadingLevel switch
        {
            1 => baseFontSize + 3.0,
            2 => baseFontSize + 1.8,
            _ => baseFontSize + 0.8
        };

        var heading = new TextBlock
        {
            FontSize = size,
            FontWeight = FontWeight.Bold,
            Foreground = HeadingBrush,
            TextWrapping = TextWrapping.Wrap,
            LetterSpacing = -0.15,
            Margin = new Thickness(0, block.HeadingLevel <= 2 ? 8 : 5, 0, 2)
        };
        AppendRuns(heading.Inlines, block.Inlines);
        return heading;
    }

    private static Grid BuildNumberedRow(int stepNumber, IReadOnlyList<MarkdownInlineSpan> spans, double baseFontSize, double lineHeight)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(0, 2, 0, 3)
        };

        var badge = new Border
        {
            MinWidth = 22,
            Height = 22,
            CornerRadius = new CornerRadius(7),
            Background = StepBadgeBg,
            BorderBrush = StepBadgeBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(5, 0),
            Margin = new Thickness(0, 1, 10, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = stepNumber.ToString(),
                FontSize = 11.5,
                FontWeight = FontWeight.Bold,
                Foreground = StepBadgeFg,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(badge, 0);

        var tb = new TextBlock
        {
            FontSize = baseFontSize,
            LineHeight = lineHeight,
            Foreground = BulletTextBrush,
            TextWrapping = TextWrapping.Wrap
        };
        AppendRuns(tb.Inlines, spans);
        Grid.SetColumn(tb, 1);

        row.Children.Add(badge);
        row.Children.Add(tb);
        return row;
    }

    private static Grid BuildBulletRow(IReadOnlyList<MarkdownInlineSpan> spans, double baseFontSize, double lineHeight)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(4, 1, 0, 2)
        };

        var dot = new Border
        {
            Width = 6,
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Background = BulletDotBrush,
            Margin = new Thickness(2, Math.Max(7, lineHeight * 0.36), 10, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(dot, 0);

        var tb = new TextBlock
        {
            FontSize = baseFontSize,
            LineHeight = lineHeight,
            Foreground = BulletTextBrush,
            TextWrapping = TextWrapping.Wrap
        };
        AppendRuns(tb.Inlines, spans);
        Grid.SetColumn(tb, 1);

        row.Children.Add(dot);
        row.Children.Add(tb);
        return row;
    }

    private static Control BuildQuoteCallout(IReadOnlyList<MarkdownInlineSpan> spans, double baseFontSize, double lineHeight)
    {
        var tb = new TextBlock
        {
            FontSize = Math.Max(12, baseFontSize - 0.5),
            LineHeight = lineHeight - 1,
            Foreground = QuoteFg,
            TextWrapping = TextWrapping.Wrap
        };
        AppendRuns(tb.Inlines, spans);

        var innerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("3,*")
        };

        var accentBar = new Border
        {
            Background = QuoteAccent,
            CornerRadius = new CornerRadius(2)
        };
        Grid.SetColumn(accentBar, 0);

        var bodyPad = new Border
        {
            Padding = new Thickness(12, 8, 12, 8),
            Child = tb
        };
        Grid.SetColumn(bodyPad, 1);

        innerGrid.Children.Add(accentBar);
        innerGrid.Children.Add(bodyPad);

        return new Border
        {
            Background = QuoteBg,
            BorderBrush = QuoteBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            ClipToBounds = true,
            Margin = new Thickness(0, 3, 0, 3),
            Child = innerGrid
        };
    }

    private static Control BuildCodeBlock(string? language, string code, double baseFontSize, Func<string, Task>? copyCallback)
    {
        var card = new Border
        {
            Background = CodeCardBg,
            BorderBrush = CodeBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            ClipToBounds = true,
            Margin = new Thickness(0, 4, 0, 4)
        };

        var stack = new StackPanel();

        var header = new Border
        {
            Background = CodeHeaderBg,
            Padding = new Thickness(12, 6),
            BorderBrush = CodeBorderBrush,
            BorderThickness = new Thickness(0, 0, 0, 1)
        };

        var headerDock = new DockPanel { LastChildFill = false };

        var langLabel = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(language) ? "terminal" : language.ToLowerInvariant(),
            FontFamily = CodeFont,
            FontSize = 11,
            FontWeight = FontWeight.SemiBold,
            Foreground = CodeLangBrush,
            VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(langLabel, Dock.Left);
        headerDock.Children.Add(langLabel);

        var copyText = new TextBlock
        {
            Text = "Sao chép lệnh",
            FontSize = 11,
            FontWeight = FontWeight.Medium,
            Foreground = CodeLangBrush
        };

        var copyBtn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(6, 2),
            CornerRadius = new CornerRadius(5),
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = copyText
        };
        copyBtn.Click += async (_, _) =>
        {
            try
            {
                if (copyCallback != null)
                {
                    await copyCallback(code);
                }
                else
                {
                    var clip = TopLevel.GetTopLevel(copyBtn)?.Clipboard;
                    if (clip != null) await clip.SetTextAsync(code);
                }

                copyText.Text = "✓ Đã chép";
                copyText.Foreground = CodeCopySuccess;
                await Task.Delay(1800);
                copyText.Text = "Sao chép lệnh";
                copyText.Foreground = CodeLangBrush;
            }
            catch
            {
                // Ignore clipboard failure
            }
        };
        DockPanel.SetDock(copyBtn, Dock.Right);
        headerDock.Children.Add(copyBtn);

        header.Child = headerDock;
        stack.Children.Add(header);

        stack.Children.Add(new Border
        {
            Padding = new Thickness(14, 11),
            Child = new SelectableTextBlock
            {
                Text = code,
                FontFamily = CodeFont,
                FontSize = Math.Max(12, baseFontSize - 1.2),
                LineHeight = Math.Round((baseFontSize - 1.2) * 1.55),
                Foreground = CodeTextBrush,
                TextWrapping = TextWrapping.Wrap
            }
        });

        card.Child = stack;
        return card;
    }

    public static void AppendRuns(InlineCollection? inlines, IReadOnlyList<MarkdownInlineSpan> spans)
    {
        if (inlines == null) return;

        foreach (var span in spans)
        {
            switch (span.Kind)
            {
                case MarkdownInlineKind.Bold:
                    inlines.Add(new Run(span.Text)
                    {
                        FontWeight = FontWeight.SemiBold,
                        Foreground = HeadingBrush
                    });
                    break;

                case MarkdownInlineKind.Code:
                    inlines.Add(new Run($" {span.Text} ")
                    {
                        FontFamily = CodeFont,
                        FontWeight = FontWeight.SemiBold,
                        Background = InlineCodeBg,
                        Foreground = InlineCodeFg
                    });
                    break;

                default:
                    inlines.Add(new Run(span.Text));
                    break;
            }
        }
    }
}
