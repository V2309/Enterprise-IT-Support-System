using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DeskPilot.Shared.Formatting;

namespace DeskPilot.Client.Helpers
{
    public static class MarkdownTextBlockHelper
    {
        private static readonly SolidColorBrush AccentIndigoBrush = CreateFrozenBrush(79, 70, 229);   // #4f46e5
        private static readonly SolidColorBrush BulletTextBrush = CreateFrozenBrush(30, 41, 59);     // #1e293b
        private static readonly SolidColorBrush PrimaryTextBrush = CreateFrozenBrush(15, 23, 42);    // #0f172a
        private static readonly FontFamily CodeFontFamily = new("Consolas, Courier New");

        public static readonly DependencyProperty MarkdownProperty =
            DependencyProperty.RegisterAttached(
                "Markdown",
                typeof(string),
                typeof(MarkdownTextBlockHelper),
                new PropertyMetadata(null, OnMarkdownChanged));

        public static string? GetMarkdown(DependencyObject obj) =>
            (string?)obj.GetValue(MarkdownProperty);

        public static void SetMarkdown(DependencyObject obj, string? value) =>
            obj.SetValue(MarkdownProperty, value);

        private static void OnMarkdownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not StackPanel panel) return;

            panel.Children.Clear();
            var markdown = e.NewValue as string;
            if (string.IsNullOrWhiteSpace(markdown)) return;

            PopulatePanel(panel, markdown);
        }

        public static StackPanel BuildFormattedPanel(string? markdown)
        {
            var panel = new StackPanel();
            PopulatePanel(panel, markdown);
            return panel;
        }

        public static void PopulatePanel(StackPanel panel, string? markdown)
        {
            var blocks = SimpleMarkdownParser.Parse(markdown);

            foreach (var block in blocks)
            {
                switch (block.Kind)
                {
                    case MarkdownBlockKind.Blank:
                        panel.Children.Add(new Border { Height = 4 });
                        break;

                    case MarkdownBlockKind.Heading:
                        var heading = new TextBlock
                        {
                            FontSize = block.HeadingLevel switch
                            {
                                1 => 14.5,
                                2 => 13.5,
                                _ => 12.8
                            },
                            FontWeight = FontWeights.SemiBold,
                            Foreground = PrimaryTextBrush,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 3, 0, 2)
                        };
                        AppendInlines(heading.Inlines, block.Inlines);
                        panel.Children.Add(heading);
                        break;

                    case MarkdownBlockKind.Bullet:
                        var row = new Grid { Margin = new Thickness(2, 2, 0, 2) };
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                        var dot = new TextBlock
                        {
                            Text = "•",
                            FontSize = 13,
                            FontWeight = FontWeights.Bold,
                            Foreground = AccentIndigoBrush,
                            Margin = new Thickness(0, 0, 7, 0),
                            VerticalAlignment = VerticalAlignment.Top
                        };
                        Grid.SetColumn(dot, 0);

                        var itemTb = new TextBlock
                        {
                            FontSize = 12.5,
                            LineHeight = 18,
                            Foreground = BulletTextBrush,
                            TextWrapping = TextWrapping.Wrap
                        };
                        AppendInlines(itemTb.Inlines, block.Inlines);
                        Grid.SetColumn(itemTb, 1);

                        row.Children.Add(dot);
                        row.Children.Add(itemTb);
                        panel.Children.Add(row);
                        break;

                    case MarkdownBlockKind.NumberedItem:
                        var numRow = new Grid { Margin = new Thickness(2, 2, 0, 2) };
                        numRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        numRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                        var numLabel = new TextBlock
                        {
                            Text = $"{block.ItemNumber}.",
                            FontSize = 12.5,
                            FontWeight = FontWeights.Bold,
                            Foreground = AccentIndigoBrush,
                            Margin = new Thickness(0, 0, 7, 0),
                            VerticalAlignment = VerticalAlignment.Top
                        };
                        Grid.SetColumn(numLabel, 0);

                        var numTb = new TextBlock
                        {
                            FontSize = 12.5,
                            LineHeight = 18,
                            Foreground = BulletTextBrush,
                            TextWrapping = TextWrapping.Wrap
                        };
                        AppendInlines(numTb.Inlines, block.Inlines);
                        Grid.SetColumn(numTb, 1);

                        numRow.Children.Add(numLabel);
                        numRow.Children.Add(numTb);
                        panel.Children.Add(numRow);
                        break;

                    case MarkdownBlockKind.CodeBlock:
                        panel.Children.Add(new Border
                        {
                            Background = CreateFrozenBrush(241, 245, 249),
                            CornerRadius = new CornerRadius(6),
                            Padding = new Thickness(10, 7, 10, 7),
                            Margin = new Thickness(0, 3, 0, 3),
                            Child = new TextBlock
                            {
                                Text = block.RawText ?? string.Empty,
                                FontFamily = CodeFontFamily,
                                FontSize = 11.5,
                                Foreground = PrimaryTextBrush,
                                TextWrapping = TextWrapping.Wrap
                            }
                        });
                        break;

                    case MarkdownBlockKind.Quote:
                    case MarkdownBlockKind.Paragraph:
                        var paragraph = new TextBlock
                        {
                            FontSize = 12.5,
                            LineHeight = 18,
                            Foreground = PrimaryTextBrush,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 1, 0, 1)
                        };
                        AppendInlines(paragraph.Inlines, block.Inlines);
                        panel.Children.Add(paragraph);
                        break;
                }
            }
        }

        private static void AppendInlines(InlineCollection inlines, IReadOnlyList<MarkdownInlineSpan> spans)
        {
            foreach (var span in spans)
            {
                switch (span.Kind)
                {
                    case MarkdownInlineKind.Bold:
                        inlines.Add(new Run(span.Text)
                        {
                            FontWeight = FontWeights.SemiBold,
                            Foreground = PrimaryTextBrush
                        });
                        break;

                    case MarkdownInlineKind.Code:
                        inlines.Add(new Run(span.Text)
                        {
                            FontFamily = CodeFontFamily,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = AccentIndigoBrush
                        });
                        break;

                    default:
                        inlines.Add(new Run(span.Text));
                        break;
                }
            }
        }

        private static SolidColorBrush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
