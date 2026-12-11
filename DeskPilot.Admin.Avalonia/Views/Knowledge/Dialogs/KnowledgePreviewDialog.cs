using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Knowledge.Dialogs;

/// <summary>
/// Hộp thoại Xem nhanh bài SOP (In-App Modal) khi Admin bấm vào thẻ nguồn trích dẫn nội bộ trong RAG Chat:
/// hiển thị đoạn khớp được AI trích dẫn + toàn bộ nội dung bài viết định dạng Markdown đẹp và nút mở Sửa tài liệu.
/// </summary>
public sealed class KnowledgePreviewDialog : UserControl
{
    public KnowledgePreviewDialog(
        DashboardViewModel viewModel,
        KnowledgeSearchHitDto hit,
        KnowledgeArticleDto? fullArticle)
    {
        var surfaceBg = Brush.Parse("#FFFFFF");
        var subtleBg = Brush.Parse("#F8FAFC");
        var borderSubtle = Brush.Parse("#EAECF0");
        var inkPrimary = Brush.Parse("#111827");
        var inkSecondary = Brush.Parse("#4B5563");
        var inkTertiary = Brush.Parse("#6B7280");
        var aiPrimary = Brush.Parse("#4F46E5");
        var aiTint = Brush.Parse("#EEF2FF");
        var aiBorder = Brush.Parse("#C7D2FE");
        var brandPrimary = Brush.Parse("#2563EB");
        var brandTint = Brush.Parse("#EFF6FF");
        var brandBorder = Brush.Parse("#BFDBFE");
        var successPrimary = Brush.Parse("#16A34A");
        var successTint = Brush.Parse("#ECFDF5");
        var successBorder = Brush.Parse("#A7F3D0");

        var card = new Border
        {
            Width = 740,
            MaxHeight = 640,
            Classes = { "modalCard" },
            Padding = new Thickness(26, 22),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var rootGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto")
        };

        // 1. Header
        var headerDock = new DockPanel { LastChildFill = true };

        var closeBtn = new Button
        {
            Classes = { "btnGhost" },
            Content = "✕ Đóng",
            Padding = new Thickness(12, 6),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Top
        };
        closeBtn.Click += (_, _) => ModalDialogService.CloseCustomModal();
        DockPanel.SetDock(closeBtn, Dock.Right);
        headerDock.Children.Add(closeBtn);

        var titleStack = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 12, 0) };

        var badgeRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6
        };

        string catLabel = fullArticle?.CategoryDisplay ?? RagChatBubbleFactory.MapCategoryDisplay(hit.Category);
        if (!string.IsNullOrWhiteSpace(catLabel))
        {
            badgeRow.Children.Add(new Border
            {
                Background = brandTint,
                BorderBrush = brandBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2),
                Child = new TextBlock
                {
                    Text = catLabel,
                    FontSize = 10.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = brandPrimary
                }
            });
        }

        if (!string.IsNullOrWhiteSpace(hit.MatchMode))
        {
            badgeRow.Children.Add(new Border
            {
                Background = aiTint,
                BorderBrush = aiBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2),
                Child = new TextBlock
                {
                    Text = $"{hit.MatchMode} • Đoạn #{hit.ChunkIndex + 1}",
                    FontSize = 10.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = aiPrimary
                }
            });
        }

        if (hit.Score > 0)
        {
            badgeRow.Children.Add(new Border
            {
                Background = successTint,
                BorderBrush = successBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2),
                Child = new TextBlock
                {
                    Text = $"Độ khớp {hit.ScorePercentDisplay}",
                    FontSize = 10.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = successPrimary
                }
            });
        }

        titleStack.Children.Add(badgeRow);
        titleStack.Children.Add(new TextBlock
        {
            Text = fullArticle?.Title ?? hit.Title,
            FontSize = 17.5,
            FontWeight = FontWeight.Bold,
            Foreground = inkPrimary,
            TextWrapping = TextWrapping.Wrap
        });

        if (fullArticle != null)
        {
            titleStack.Children.Add(new TextBlock
            {
                Text = $"Tác giả: {fullArticle.Author}  •  Cập nhật: {fullArticle.UpdatedAtDisplay}  •  {fullArticle.EmbeddingBadgeText}",
                FontSize = 11.5,
                Foreground = inkTertiary
            });
        }

        headerDock.Children.Add(titleStack);
        Grid.SetRow(headerDock, 0);
        rootGrid.Children.Add(headerDock);

        // 2. Highlighted Matched Chunk Callout
        var matchedStack = new StackPanel { Spacing = 4 };
        matchedStack.Children.Add(new TextBlock
        {
            Text = $"✦ ĐOẠN TRÍCH DẪN KHỚP NHẤT (ĐOẠN #{hit.ChunkIndex + 1})",
            FontSize = 10,
            FontWeight = FontWeight.Bold,
            Foreground = aiPrimary,
            LetterSpacing = 0.5
        });
        matchedStack.Children.Add(new SelectableTextBlock
        {
            Text = hit.CleanSnippet,
            FontSize = 12.5,
            LineHeight = 19,
            Foreground = inkSecondary,
            TextWrapping = TextWrapping.Wrap
        });

        var matchedBox = new Border
        {
            Background = aiTint,
            BorderBrush = aiBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(13, 10),
            Margin = new Thickness(0, 14, 0, 12),
            Child = matchedStack
        };
        Grid.SetRow(matchedBox, 1);
        rootGrid.Children.Add(matchedBox);

        // 3. Full Document Markdown Viewer
        string markdownToRender = !string.IsNullOrWhiteSpace(fullArticle?.Content)
            ? fullArticle!.Content
            : hit.Snippet;

        var docScroll = new ScrollViewer
        {
            MaxHeight = 340,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(16, 14),
            Content = MarkdownRenderer.BuildPanel(markdownToRender, baseFontSize: 13.2)
        };

        var docContainer = new Border
        {
            Background = subtleBg,
            BorderBrush = borderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            Child = docScroll
        };
        Grid.SetRow(docContainer, 2);
        rootGrid.Children.Add(docContainer);

        // 4. Footer Actions
        var footer = new DockPanel
        {
            LastChildFill = false,
            Margin = new Thickness(0, 14, 0, 0)
        };

        var btnCloseBottom = new Button
        {
            Classes = { "btnGhost" },
            Content = "Đóng",
            Padding = new Thickness(16, 8)
        };
        btnCloseBottom.Click += (_, _) => ModalDialogService.CloseCustomModal();

        var rightBtns = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8
        };
        rightBtns.Children.Add(btnCloseBottom);

        if (fullArticle != null)
        {
            var btnEdit = new Button
            {
                Classes = { "btnPrimary" },
                Content = "✎ Sửa tài liệu SOP này",
                Padding = new Thickness(16, 8)
            };
            btnEdit.Click += (_, _) =>
            {
                ModalDialogService.CloseCustomModal();
                ModalDialogService.ShowCustomModal(new KnowledgeEditDialog(viewModel, fullArticle));
            };
            rightBtns.Children.Add(btnEdit);
        }

        DockPanel.SetDock(rightBtns, Dock.Right);
        footer.Children.Add(rightBtns);
        Grid.SetRow(footer, 3);
        rootGrid.Children.Add(footer);

        card.Child = rootGrid;
        Content = card;
    }
}
