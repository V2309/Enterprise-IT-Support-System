using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using DeskPilot.Shared.Formatting;

namespace DeskPilot.Admin.Avalonia.Helpers;

/// <summary>
/// Renders <see cref="SimpleMarkdownParser"/> blocks into Avalonia controls.
/// </summary>
public static class MarkdownRenderer
{
    private static readonly IBrush HeadingBrush = Brush.Parse("#0F172A");
    private static readonly IBrush BulletDotBrush = Brush.Parse("#4F46E5");
    private static readonly IBrush BulletTextBrush = Brush.Parse("#1E293B");
    private static readonly IBrush ParagraphBrush = Brush.Parse("#0F172A");
    private static readonly FontFamily CodeFont = new("Consolas, Courier New");

    public static StackPanel BuildPanel(string? markdown)
    {
        var panel = new StackPanel { Spacing = 4 };
        foreach (var block in SimpleMarkdownParser.Parse(markdown))
        {
            switch (block.Kind)
            {
                case MarkdownBlockKind.Blank:
                    panel.Children.Add(new Border { Height = 3 });
                    break;

                case MarkdownBlockKind.Heading:
                    var heading = new TextBlock
                    {
                        FontSize = 13,
                        FontWeight = FontWeight.Bold,
                        Foreground = HeadingBrush,
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 2)
                    };
                    AppendRuns(heading.Inlines, block.Inlines);
                    panel.Children.Add(heading);
                    break;

                case MarkdownBlockKind.Bullet:
                    panel.Children.Add(BuildBulletRow(block.Inlines));
                    break;

                default:
                    var paragraph = new TextBlock
                    {
                        FontSize = 12.5,
                        LineHeight = 18,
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

    private static Grid BuildBulletRow(IReadOnlyList<MarkdownInlineSpan> spans)
    {
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*"),
            Margin = new Thickness(4, 1, 0, 2)
        };

        var dot = new TextBlock
        {
            Text = "•",
            FontSize = 13,
            FontWeight = FontWeight.Bold,
            Foreground = BulletDotBrush,
            Margin = new Thickness(0, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetColumn(dot, 0);

        var tb = new TextBlock
        {
            FontSize = 12.5,
            LineHeight = 18,
            Foreground = BulletTextBrush,
            TextWrapping = TextWrapping.Wrap
        };
        AppendRuns(tb.Inlines, spans);
        Grid.SetColumn(tb, 1);

        row.Children.Add(dot);
        row.Children.Add(tb);
        return row;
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
                    inlines.Add(new Run(span.Text)
                    {
                        FontFamily = CodeFont,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = BulletDotBrush
                    });
                    break;

                default:
                    inlines.Add(new Run(span.Text));
                    break;
            }
        }
    }
}
