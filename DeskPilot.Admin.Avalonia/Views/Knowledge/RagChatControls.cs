using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using DeskPilot.Admin.Avalonia.Helpers;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views.Knowledge;

internal enum RagChatMode
{
    HybridStandard,
    HybridDeep,
    SearchOnly
}

internal enum ThinkingStepState
{
    Pending,
    Running,
    Completed,
    Failed
}

/// <summary>
/// Editorial AI multi-turn User &amp; Assistant chat turns:
/// gradient user bubbles, gradient AI avatar, collapsible Thinking accordion, rich Markdown body,
/// horizontal interactive citation cards (with match score bar &amp; SOP Quick-Preview callback),
/// Copy &amp; Regenerate actions.
/// </summary>
internal static class RagChatBubbleFactory
{
    private static readonly IBrush WhiteBrush = Brushes.White;
    private static readonly IBrush InkPrimary = Brush.Parse("#111827");
    private static readonly IBrush InkSecondary = Brush.Parse("#374151");
    private static readonly IBrush InkTertiary = Brush.Parse("#6B7280");
    private static readonly IBrush InkMuted = Brush.Parse("#9CA3AF");
    private static readonly IBrush BorderSubtle = Brush.Parse("#EAECF0");
    private static readonly IBrush BorderHover = Brush.Parse("#C7D2FE");
    private static readonly IBrush SurfaceWhite = Brush.Parse("#FFFFFF");
    private static readonly IBrush SurfaceSubtle = Brush.Parse("#F8FAFC");
    private static readonly IBrush SurfaceMuted = Brush.Parse("#F3F4F6");
    private static readonly IBrush AiPrimary = Brush.Parse("#4F46E5");
    private static readonly IBrush AiTint = Brush.Parse("#EEF2FF");
    private static readonly IBrush AiTintBorder = Brush.Parse("#C7D2FE");
    private static readonly IBrush BrandPrimary = Brush.Parse("#2563EB");
    private static readonly IBrush BrandTint = Brush.Parse("#EFF6FF");
    private static readonly IBrush BrandTintBorder = Brush.Parse("#BFDBFE");
    private static readonly IBrush SuccessPrimary = Brush.Parse("#16A34A");
    private static readonly IBrush SuccessTint = Brush.Parse("#ECFDF5");
    private static readonly IBrush SuccessBorder = Brush.Parse("#A7F3D0");
    private static readonly IBrush DangerPrimary = Brush.Parse("#DC2626");
    private static readonly IBrush DangerTint = Brush.Parse("#FEF2F2");
    private static readonly IBrush DangerBorder = Brush.Parse("#FECACA");
    private static readonly IBrush StepPendingDot = Brush.Parse("#D1D5DB");
    private static readonly FontFamily MonoFont = new("Cascadia Code, Consolas, Courier New, monospace");

    private static readonly LinearGradientBrush UserBubbleGradient = new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new GradientStop(Color.Parse("#2563EB"), 0),
            new GradientStop(Color.Parse("#1D4ED8"), 1)
        }
    };

    private static readonly LinearGradientBrush AiAvatarGradient = new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops = new GradientStops
        {
            new GradientStop(Color.Parse("#4F46E5"), 0),
            new GradientStop(Color.Parse("#2563EB"), 1)
        }
    };

    public static Control BuildUserBubble(string text, DateTime timestamp)
    {
        var container = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            MaxWidth = 580,
            Spacing = 4,
            Margin = new Thickness(72, 4, 0, 2)
        };

        var bubble = new Border
        {
            Background = UserBubbleGradient,
            CornerRadius = new CornerRadius(18, 18, 4, 18),
            Padding = new Thickness(16, 11),
            BoxShadow = BoxShadows.Parse("0 2 8 0 #182563EB"),
            Child = new SelectableTextBlock
            {
                Text = text,
                Foreground = WhiteBrush,
                FontSize = 14,
                LineHeight = 21,
                TextWrapping = TextWrapping.Wrap
            }
        };

        var timeText = new TextBlock
        {
            Text = $"Bạn • {timestamp:HH:mm}",
            FontSize = 10.5,
            Foreground = InkMuted,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 4, 0)
        };

        container.Children.Add(bubble);
        container.Children.Add(timeText);
        return container;
    }

    public static RagAssistantTurnView BuildAssistantTurn(
        RagChatMode mode,
        Func<string, Task> copyToClipboardAsync,
        Func<KnowledgeSearchHitDto, Task>? onInternalCitationClicked = null,
        Func<Task>? onRegenerateClicked = null)
    {
        return new RagAssistantTurnView(mode, copyToClipboardAsync, onInternalCitationClicked, onRegenerateClicked);
    }

    internal static string MapCategoryDisplay(string? category) => category switch
    {
        "Network" => "Mạng & VPN",
        "Printer" => "Máy in",
        "Software" => "Phần mềm",
        "Hardware" => "Phần cứng",
        "Security" => "Bảo mật",
        "Policy" => "Quy định IT",
        "General" => "Chung",
        _ => string.IsNullOrWhiteSpace(category) ? string.Empty : category
    };

    internal sealed class RagAssistantTurnView
    {
        private readonly Func<string, Task> _copyToClipboardAsync;
        private readonly Func<KnowledgeSearchHitDto, Task>? _onInternalCitationClicked;
        private readonly Func<Task>? _onRegenerateClicked;
        private readonly Ellipse _liveDot;
        private readonly TextBlock _doneSparkle;
        private readonly TextBlock _thinkingHeaderText;
        private readonly TextBlock _chevronText;
        private readonly Border _thinkingDetailsPanel;
        private readonly List<StepRow> _steps = new();
        private readonly Border _pipelineLogContainer;
        private readonly SelectableTextBlock _pipelineLogText;
        private readonly ContentControl _answerBodyHost;
        private readonly StackPanel _citationsContainer;
        private readonly DockPanel _footerBar;
        private readonly TextBlock _footerModelText;
        private readonly TextBlock _footerTimeText;
        private readonly Button _copyButton;
        private readonly TextBlock _copyButtonLabel;
        private readonly Button _regenerateButton;

        private bool _isExpanded = true;
        private bool _pulseHigh = true;
        private bool _isStreaming;
        private long _lastStreamRenderTicks;
        private string _rawAnswerText = string.Empty;
        private readonly StringBuilder _streamBuffer = new();

        public Control Root { get; }

        public RagAssistantTurnView(
            RagChatMode mode,
            Func<string, Task> copyToClipboardAsync,
            Func<KnowledgeSearchHitDto, Task>? onInternalCitationClicked,
            Func<Task>? onRegenerateClicked)
        {
            _copyToClipboardAsync = copyToClipboardAsync;
            _onInternalCitationClicked = onInternalCitationClicked;
            _onRegenerateClicked = onRegenerateClicked;

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*"),
                Margin = new Thickness(0, 4, 24, 6)
            };

            // Left Gradient AI Avatar Badge
            var avatar = new Border
            {
                Width = 32,
                Height = 32,
                CornerRadius = new CornerRadius(10),
                Background = AiAvatarGradient,
                BoxShadow = BoxShadows.Parse("0 2 6 0 #264F46E5"),
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 12, 0),
                Child = new TextBlock
                {
                    Text = "✦",
                    FontSize = 13.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = WhiteBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(avatar, 0);
            row.Children.Add(avatar);

            // Right Editorial Content Column
            var contentStack = new StackPanel
            {
                Spacing = 11,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            Grid.SetColumn(contentStack, 1);
            row.Children.Add(contentStack);

            // 1. Collapsible Thinking / Reasoning Pill-Card
            var thinkingCard = new Border
            {
                Background = SurfaceSubtle,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                ClipToBounds = true
            };

            var thinkingStack = new StackPanel();
            thinkingCard.Child = thinkingStack;

            _liveDot = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = AiPrimary,
                VerticalAlignment = VerticalAlignment.Center
            };

            _doneSparkle = new TextBlock
            {
                Text = "✦",
                FontSize = 11.5,
                FontWeight = FontWeight.Bold,
                Foreground = AiPrimary,
                VerticalAlignment = VerticalAlignment.Center,
                IsVisible = false
            };

            _thinkingHeaderText = new TextBlock
            {
                Text = "Đang suy luận... 0.0s",
                FontSize = 12.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = InkSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };

            _chevronText = new TextBlock
            {
                Text = "⌃",
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                Foreground = InkTertiary,
                VerticalAlignment = VerticalAlignment.Center
            };

            var headerGrid = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(_chevronText, Dock.Right);
            headerGrid.Children.Add(_chevronText);

            var headerLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };
            headerLeft.Children.Add(_liveDot);
            headerLeft.Children.Add(_doneSparkle);
            headerLeft.Children.Add(_thinkingHeaderText);
            headerGrid.Children.Add(headerLeft);

            var toggleBtn = new Button
            {
                Classes = { "ragThinkingToggle" },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = headerGrid
            };
            toggleBtn.Click += (_, _) => SetExpanded(!_isExpanded);
            thinkingStack.Children.Add(toggleBtn);

            var detailsStack = new StackPanel { Spacing = 7 };
            string step3Label = mode == RagChatMode.SearchOnly
                ? "Xếp hạng kết quả & trích xuất đoạn nội dung khớp nhất"
                : "Tổng hợp câu trả lời Streaming & đối chiếu nguồn trích dẫn";

            _steps.Add(new StepRow("Phân tích câu hỏi & tạo Vector Embedding (768-dim)"));
            _steps.Add(new StepRow("Truy xuất Hybrid Search (Okapi BM25 + Semantic Vector)"));
            _steps.Add(new StepRow(step3Label));

            foreach (var step in _steps)
            {
                detailsStack.Children.Add(step.Root);
            }
            _steps[0].SetState(ThinkingStepState.Running);

            _pipelineLogText = new SelectableTextBlock
            {
                FontFamily = MonoFont,
                FontSize = 11.5,
                LineHeight = 17,
                Foreground = InkTertiary,
                TextWrapping = TextWrapping.Wrap
            };

            var logInner = new StackPanel { Spacing = 3 };
            logInner.Children.Add(new TextBlock
            {
                Text = "PIPELINE TRACE (SERVER LOG)",
                FontSize = 9.5,
                FontWeight = FontWeight.Bold,
                Foreground = InkMuted,
                LetterSpacing = 0.5
            });
            logInner.Children.Add(_pipelineLogText);

            _pipelineLogContainer = new Border
            {
                IsVisible = false,
                Background = WhiteBrush,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 7),
                Margin = new Thickness(0, 4, 0, 0),
                Child = logInner
            };
            detailsStack.Children.Add(_pipelineLogContainer);

            _thinkingDetailsPanel = new Border
            {
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(12, 10),
                Child = detailsStack,
                IsVisible = true
            };
            thinkingStack.Children.Add(_thinkingDetailsPanel);
            contentStack.Children.Add(thinkingCard);

            // 2. Editorial Markdown Answer Body
            _answerBodyHost = new ContentControl
            {
                IsVisible = false,
                Margin = new Thickness(2, 2, 0, 0)
            };
            contentStack.Children.Add(_answerBodyHost);

            // 3. Horizontal Citation Cards Strip
            _citationsContainer = new StackPanel
            {
                IsVisible = false,
                Spacing = 7,
                Margin = new Thickness(0, 4, 0, 0)
            };
            contentStack.Children.Add(_citationsContainer);

            // 4. Footer Bar (Model badge, latency, Regenerate, Copy)
            _footerModelText = new TextBlock
            {
                Text = "Hybrid RAG",
                FontSize = 10.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = InkTertiary
            };

            var modelBadge = new Border
            {
                Background = SurfaceMuted,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 2.5),
                VerticalAlignment = VerticalAlignment.Center,
                Child = _footerModelText
            };

            _footerTimeText = new TextBlock
            {
                FontSize = 10.5,
                Foreground = InkMuted,
                VerticalAlignment = VerticalAlignment.Center
            };

            var footerLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center
            };
            footerLeft.Children.Add(modelBadge);
            footerLeft.Children.Add(_footerTimeText);

            _copyButtonLabel = new TextBlock
            {
                Text = "⧉ Sao chép",
                FontSize = 11,
                FontWeight = FontWeight.Medium,
                Foreground = InkTertiary
            };

            _copyButton = new Button
            {
                Classes = { "ragCopyBtn" },
                Content = _copyButtonLabel
            };
            _copyButton.Click += async (_, _) => await HandleCopyClickAsync();

            _regenerateButton = new Button
            {
                Classes = { "ragCopyBtn" },
                IsVisible = _onRegenerateClicked != null,
                Content = new TextBlock
                {
                    Text = "↻ Hỏi lại",
                    FontSize = 11,
                    FontWeight = FontWeight.Medium,
                    Foreground = InkTertiary
                }
            };
            ToolTip.SetTip(_regenerateButton, "Tổng hợp lại câu trả lời cho câu hỏi này");
            _regenerateButton.Click += async (_, _) =>
            {
                if (_onRegenerateClicked != null) await _onRegenerateClicked();
            };

            var footerRight = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                VerticalAlignment = VerticalAlignment.Center
            };
            footerRight.Children.Add(_regenerateButton);
            footerRight.Children.Add(_copyButton);

            _footerBar = new DockPanel
            {
                IsVisible = false,
                LastChildFill = false,
                Margin = new Thickness(0, 2, 0, 0)
            };
            DockPanel.SetDock(footerLeft, Dock.Left);
            DockPanel.SetDock(footerRight, Dock.Right);
            _footerBar.Children.Add(footerLeft);
            _footerBar.Children.Add(footerRight);

            contentStack.Children.Add(_footerBar);
            Root = row;
        }

        public string CurrentText => _rawAnswerText;

        public void UpdateThinkingProgress(double elapsedSeconds)
        {
            _pulseHigh = !_pulseHigh;
            _liveDot.Opacity = _pulseHigh ? 1.0 : 0.3;

            if (_isStreaming)
            {
                _thinkingHeaderText.Text = $"Đang trả lời trực tiếp... {elapsedSeconds:0.0}s";
                _steps[0].SetState(ThinkingStepState.Completed);
                _steps[1].SetState(ThinkingStepState.Completed);
                _steps[2].SetState(ThinkingStepState.Running);
                return;
            }

            _thinkingHeaderText.Text = $"Đang suy luận... {elapsedSeconds:0.0}s";

            if (elapsedSeconds >= 1.15)
            {
                _steps[0].SetState(ThinkingStepState.Completed);
                _steps[1].SetState(ThinkingStepState.Completed);
                _steps[2].SetState(ThinkingStepState.Running);
            }
            else if (elapsedSeconds >= 0.45)
            {
                _steps[0].SetState(ThinkingStepState.Completed);
                _steps[1].SetState(ThinkingStepState.Running);
                _steps[2].SetState(ThinkingStepState.Pending);
            }
            else
            {
                _steps[0].SetState(ThinkingStepState.Running);
                _steps[1].SetState(ThinkingStepState.Pending);
                _steps[2].SetState(ThinkingStepState.Pending);
            }
        }

        public void AppendStreamDelta(string delta)
        {
            if (string.IsNullOrEmpty(delta)) return;

            _streamBuffer.Append(delta);
            _rawAnswerText = _streamBuffer.ToString();

            if (!_isStreaming)
            {
                _isStreaming = true;
                _steps[0].SetState(ThinkingStepState.Completed);
                _steps[1].SetState(ThinkingStepState.Completed);
                _steps[2].SetState(ThinkingStepState.Running);
                SetExpanded(false);
                _answerBodyHost.IsVisible = true;
            }

            long nowTicks = Environment.TickCount64;
            if (nowTicks - _lastStreamRenderTicks >= 55)
            {
                _lastStreamRenderTicks = nowTicks;
                _answerBodyHost.Content = MarkdownRenderer.BuildPanel(_rawAnswerText + " ▍", baseFontSize: 14, copyCallback: _copyToClipboardAsync);
            }
        }

        public void CompleteWithSuccess(
            string answerMarkdown,
            IReadOnlyList<KnowledgeSearchHitDto>? citations,
            IReadOnlyList<string>? pipelineLogs,
            string modelLabel,
            double elapsedSeconds,
            long latencyMs)
        {
            _isStreaming = false;
            _rawAnswerText = answerMarkdown;

            foreach (var step in _steps)
            {
                step.SetState(ThinkingStepState.Completed);
            }

            _liveDot.IsVisible = false;
            _doneSparkle.IsVisible = true;

            double displaySeconds = latencyMs > 0 ? latencyMs / 1000.0 : elapsedSeconds;
            int citationCount = citations?.Count ?? 0;

            _thinkingHeaderText.Text = citationCount > 0
                ? $"Đã suy luận trong {displaySeconds:0.0}s • {citationCount} nguồn trích dẫn"
                : $"Đã suy luận trong {displaySeconds:0.0}s";
            _thinkingHeaderText.Foreground = InkPrimary;

            if (pipelineLogs is { Count: > 0 })
            {
                _pipelineLogText.Text = string.Join("\n", pipelineLogs);
                _pipelineLogContainer.IsVisible = true;
            }

            SetExpanded(false);

            _answerBodyHost.Content = MarkdownRenderer.BuildPanel(answerMarkdown, baseFontSize: 14, copyCallback: _copyToClipboardAsync);
            _answerBodyHost.IsVisible = true;

            RenderCitations(citations);

            _footerModelText.Text = string.IsNullOrWhiteSpace(modelLabel) ? "Hybrid RAG" : modelLabel;
            _footerTimeText.Text = latencyMs > 0
                ? $"{displaySeconds:0.0}s ({latencyMs} ms) • {DateTime.Now:HH:mm}"
                : $"{displaySeconds:0.0}s • {DateTime.Now:HH:mm}";
            _footerBar.IsVisible = true;
        }

        public void CompleteStopped(double elapsedSeconds)
        {
            _isStreaming = false;
            foreach (var step in _steps)
            {
                if (step.CurrentState == ThinkingStepState.Running)
                    step.SetState(ThinkingStepState.Completed);
            }

            _liveDot.IsVisible = false;
            _doneSparkle.IsVisible = true;
            _thinkingHeaderText.Text = $"Đã dừng trả lời sau {elapsedSeconds:0.0}s";
            _thinkingHeaderText.Foreground = InkSecondary;
            SetExpanded(false);

            var textToShow = string.IsNullOrWhiteSpace(_rawAnswerText)
                ? "_Đã dừng tạo câu trả lời theo yêu cầu của bạn._"
                : _rawAnswerText + "\n\n> _Đã dừng tạo tiếp theo yêu cầu._";

            _answerBodyHost.Content = MarkdownRenderer.BuildPanel(textToShow, baseFontSize: 14, copyCallback: _copyToClipboardAsync);
            _answerBodyHost.IsVisible = true;

            _footerModelText.Text = "Đã dừng";
            _footerTimeText.Text = $"{elapsedSeconds:0.0}s • {DateTime.Now:HH:mm}";
            _footerBar.IsVisible = true;
        }

        public void CompleteWithError(string errorMessage, double elapsedSeconds)
        {
            _isStreaming = false;
            _rawAnswerText = errorMessage;

            foreach (var step in _steps)
            {
                if (step.CurrentState == ThinkingStepState.Running)
                    step.SetState(ThinkingStepState.Failed);
            }

            _liveDot.IsVisible = false;
            _doneSparkle.Text = "!";
            _doneSparkle.Foreground = DangerPrimary;
            _doneSparkle.IsVisible = true;

            _thinkingHeaderText.Text = $"Truy xuất gián đoạn sau {elapsedSeconds:0.0}s";
            _thinkingHeaderText.Foreground = DangerPrimary;

            SetExpanded(false);

            _answerBodyHost.Content = new Border
            {
                Background = DangerTint,
                BorderBrush = DangerBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(13, 10),
                Child = new TextBlock
                {
                    Text = $"Không thể hoàn tất truy xuất RAG: {errorMessage}",
                    Foreground = DangerPrimary,
                    FontSize = 13.5,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            _answerBodyHost.IsVisible = true;

            _footerModelText.Text = "Lỗi kết nối";
            _footerTimeText.Text = $"{elapsedSeconds:0.0}s • {DateTime.Now:HH:mm}";
            _copyButton.IsVisible = false;
            _footerBar.IsVisible = true;
        }

        private void SetExpanded(bool expanded)
        {
            _isExpanded = expanded;
            _thinkingDetailsPanel.IsVisible = expanded;
            _chevronText.Text = expanded ? "⌃" : "⌄";
        }

        private void RenderCitations(IReadOnlyList<KnowledgeSearchHitDto>? citations)
        {
            _citationsContainer.Children.Clear();
            if (citations == null || citations.Count == 0)
            {
                _citationsContainer.IsVisible = false;
                return;
            }

            bool allWeb = citations.All(IsWebCitation);
            var headerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Margin = new Thickness(2, 2, 0, 0)
            };
            headerRow.Children.Add(new TextBlock
            {
                Text = allWeb
                    ? $"🌐 NGUỒN THAM KHẢO WEB ({citations.Count})"
                    : $"📚 NGUỒN TRÍCH DẪN SOP ({citations.Count})",
                FontSize = 10.5,
                FontWeight = FontWeight.Bold,
                Foreground = InkTertiary,
                LetterSpacing = 0.5
            });
            headerRow.Children.Add(new TextBlock
            {
                Text = allWeb ? "• Bấm để mở trang web" : "• Bấm vào thẻ để đọc toàn bộ bài SOP",
                FontSize = 10.5,
                Foreground = InkMuted
            });
            _citationsContainer.Children.Add(headerRow);

            var wrap = new WrapPanel
            {
                Orientation = Orientation.Horizontal
            };

            for (int idx = 0; idx < citations.Count; idx++)
            {
                var hit = citations[idx];
                bool isWeb = IsWebCitation(hit);
                bool hasValidUrl = TryGetSafeHttpUri(hit.SourceUrl, out var safeUri);
                bool isClickableInternal = !isWeb && hit.ArticleId != Guid.Empty && _onInternalCitationClicked != null;

                var card = new Border
                {
                    Width = citations.Count == 1 ? 520 : 252,
                    Background = SurfaceWhite,
                    BorderBrush = isWeb ? BrandTintBorder : BorderSubtle,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(12, 10),
                    Margin = new Thickness(0, 0, 8, 8),
                    BoxShadow = BoxShadows.Parse("0 1 3 0 #080F172A")
                };

                var cardStack = new StackPanel { Spacing = 6 };

                // Top Row: [1] Index pill + Category/Web badge + Score %
                var topDock = new DockPanel { LastChildFill = false };

                var leftPills = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 5,
                    VerticalAlignment = VerticalAlignment.Center
                };

                leftPills.Children.Add(new Border
                {
                    MinWidth = 20,
                    Height = 19,
                    CornerRadius = new CornerRadius(6),
                    Background = isWeb ? BrandTint : AiTint,
                    BorderBrush = isWeb ? BrandTintBorder : AiTintBorder,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(5, 0),
                    Child = new TextBlock
                    {
                        Text = $"{idx + 1}",
                        FontSize = 10,
                        FontWeight = FontWeight.Bold,
                        Foreground = isWeb ? BrandPrimary : AiPrimary,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                });

                string badgeText = isWeb ? "🌐 Web" : MapCategoryDisplay(hit.Category);
                if (!string.IsNullOrWhiteSpace(badgeText))
                {
                    leftPills.Children.Add(new Border
                    {
                        Background = SurfaceSubtle,
                        BorderBrush = BorderSubtle,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(6),
                        Padding = new Thickness(6, 1.5),
                        Child = new TextBlock
                        {
                            Text = badgeText,
                            FontSize = 10,
                            FontWeight = FontWeight.SemiBold,
                            Foreground = InkSecondary
                        }
                    });
                }

                DockPanel.SetDock(leftPills, Dock.Left);
                topDock.Children.Add(leftPills);

                if (hit.Score > 0)
                {
                    var scoreText = new TextBlock
                    {
                        Text = hit.ScorePercentDisplay,
                        FontSize = 10.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = SuccessPrimary,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    DockPanel.SetDock(scoreText, Dock.Right);
                    topDock.Children.Add(scoreText);
                }

                cardStack.Children.Add(topDock);

                // Title
                cardStack.Children.Add(new TextBlock
                {
                    Text = hit.Title,
                    FontSize = 12.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = InkPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxLines = 1
                });

                // Snippet (2 lines)
                if (!string.IsNullOrWhiteSpace(hit.CleanSnippet))
                {
                    cardStack.Children.Add(new TextBlock
                    {
                        Text = hit.CleanSnippet,
                        FontSize = 11.5,
                        LineHeight = 16.5,
                        Foreground = InkTertiary,
                        TextWrapping = TextWrapping.Wrap,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxLines = 2
                    });
                }

                // Match Progress Bar + Action hint
                var bottomStack = new StackPanel { Spacing = 4, Margin = new Thickness(0, 2, 0, 0) };
                if (hit.Score > 0)
                {
                    double clamped = Math.Clamp(hit.Score, 0.08, 1.0);
                    var track = new Grid
                    {
                        Height = 3.5,
                        ColumnDefinitions = new ColumnDefinitions($"{clamped:0.##}*,{Math.Max(0.01, 1.0 - clamped):0.##}*")
                    };
                    var fill = new Border
                    {
                        Background = isWeb ? BrandPrimary : AiPrimary,
                        CornerRadius = new CornerRadius(2)
                    };
                    var rest = new Border
                    {
                        Background = SurfaceMuted,
                        CornerRadius = new CornerRadius(2)
                    };
                    Grid.SetColumn(fill, 0);
                    Grid.SetColumn(rest, 1);
                    track.Children.Add(fill);
                    track.Children.Add(rest);
                    bottomStack.Children.Add(track);
                }

                if (hasValidUrl && safeUri != null)
                {
                    bottomStack.Children.Add(new TextBlock
                    {
                        Text = $"{FormatDisplayUrl(safeUri)}  ↗",
                        FontSize = 10.5,
                        FontWeight = FontWeight.Medium,
                        Foreground = BrandPrimary,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }
                else if (isClickableInternal)
                {
                    bottomStack.Children.Add(new TextBlock
                    {
                        Text = $"Đoạn #{hit.ChunkIndex + 1} • {hit.MatchMode}  → Xem SOP",
                        FontSize = 10.5,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = AiPrimary
                    });
                }

                cardStack.Children.Add(bottomStack);
                card.Child = cardStack;

                // Hover & Click Interaction
                if ((hasValidUrl && safeUri != null) || isClickableInternal)
                {
                    var defaultBorder = isWeb ? BrandTintBorder : BorderSubtle;
                    card.Cursor = new Cursor(StandardCursorType.Hand);
                    card.PointerEntered += (_, _) =>
                    {
                        card.BorderBrush = isWeb ? BrandPrimary : BorderHover;
                        card.Background = isWeb ? BrandTint : SurfaceSubtle;
                    };
                    card.PointerExited += (_, _) =>
                    {
                        card.BorderBrush = defaultBorder;
                        card.Background = SurfaceWhite;
                    };

                    if (hasValidUrl && safeUri != null)
                    {
                        string targetUrl = safeUri.AbsoluteUri;
                        ToolTip.SetTip(card, $"Mở nguồn web: {targetUrl}");
                        card.PointerPressed += (_, e) =>
                        {
                            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
                            {
                                OpenSafeUrl(targetUrl);
                                e.Handled = true;
                            }
                        };
                    }
                    else if (isClickableInternal)
                    {
                        var capturedHit = hit;
                        ToolTip.SetTip(card, $"Bấm để đọc toàn bộ bài SOP: {hit.Title}");
                        card.PointerPressed += async (_, e) =>
                        {
                            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed && _onInternalCitationClicked != null)
                            {
                                e.Handled = true;
                                await _onInternalCitationClicked(capturedHit);
                            }
                        };
                    }
                }

                wrap.Children.Add(card);
            }

            _citationsContainer.Children.Add(wrap);
            _citationsContainer.IsVisible = true;
        }

        private static bool IsWebCitation(KnowledgeSearchHitDto hit)
        {
            if (!string.IsNullOrWhiteSpace(hit.SourceUrl)) return true;
            if (!string.IsNullOrWhiteSpace(hit.MatchMode) &&
                (hit.MatchMode.Contains("Tavily", StringComparison.OrdinalIgnoreCase) ||
                 hit.MatchMode.Contains("Web", StringComparison.OrdinalIgnoreCase)))
                return true;
            return string.Equals(hit.Category, "Web", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryGetSafeHttpUri(string? url, out Uri? uri)
        {
            uri = null;
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed)) return false;
            if (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps) return false;
            uri = parsed;
            return true;
        }

        private static string FormatDisplayUrl(Uri uri)
        {
            string host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                ? uri.Host[4..]
                : uri.Host;
            string path = uri.AbsolutePath.TrimEnd('/');
            if (string.IsNullOrEmpty(path) || path == "/") return host;
            string combined = host + path;
            return combined.Length > 42 ? combined[..39] + "…" : combined;
        }

        private static void OpenSafeUrl(string? url)
        {
            if (!TryGetSafeHttpUri(url, out var safeUri) || safeUri == null) return;
            try
            {
                Process.Start(new ProcessStartInfo(safeUri.AbsoluteUri)
                {
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore browser launch failures on restricted environments
            }
        }

        private async Task HandleCopyClickAsync()
        {
            if (string.IsNullOrWhiteSpace(_rawAnswerText)) return;

            try
            {
                await _copyToClipboardAsync(_rawAnswerText);
                _copyButtonLabel.Text = "✓ Đã sao chép";
                _copyButtonLabel.Foreground = SuccessPrimary;
                await Task.Delay(2000);
                _copyButtonLabel.Text = "⧉ Sao chép";
                _copyButtonLabel.Foreground = InkTertiary;
            }
            catch
            {
                // Ignore clipboard errors
            }
        }
    }

    private sealed class StepRow
    {
        private readonly Border _iconHost;
        private readonly TextBlock _labelText;

        public ThinkingStepState CurrentState { get; private set; } = ThinkingStepState.Pending;
        public Control Root { get; }

        public StepRow(string title)
        {
            _iconHost = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                VerticalAlignment = VerticalAlignment.Center
            };

            _labelText = new TextBlock
            {
                Text = title,
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };

            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*")
            };
            Grid.SetColumn(_iconHost, 0);
            _iconHost.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(_labelText, 1);

            grid.Children.Add(_iconHost);
            grid.Children.Add(_labelText);

            Root = grid;
            SetState(ThinkingStepState.Pending);
        }

        public void SetState(ThinkingStepState state)
        {
            if (CurrentState == state && _iconHost.Child != null) return;
            CurrentState = state;

            switch (state)
            {
                case ThinkingStepState.Pending:
                    _iconHost.Background = Brushes.Transparent;
                    _iconHost.Child = new Ellipse
                    {
                        Width = 6,
                        Height = 6,
                        Fill = StepPendingDot,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    _labelText.Foreground = InkMuted;
                    _labelText.FontWeight = FontWeight.Normal;
                    break;

                case ThinkingStepState.Running:
                    _iconHost.Background = AiTint;
                    _iconHost.Child = new Ellipse
                    {
                        Width = 7,
                        Height = 7,
                        Fill = AiPrimary,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    _labelText.Foreground = AiPrimary;
                    _labelText.FontWeight = FontWeight.SemiBold;
                    break;

                case ThinkingStepState.Completed:
                    _iconHost.Background = SuccessTint;
                    _iconHost.Child = new TextBlock
                    {
                        Text = "✓",
                        FontSize = 10,
                        FontWeight = FontWeight.Bold,
                        Foreground = SuccessPrimary,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    _labelText.Foreground = InkSecondary;
                    _labelText.FontWeight = FontWeight.Normal;
                    break;

                case ThinkingStepState.Failed:
                    _iconHost.Background = DangerTint;
                    _iconHost.Child = new TextBlock
                    {
                        Text = "✕",
                        FontSize = 9.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = DangerPrimary,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    _labelText.Foreground = DangerPrimary;
                    _labelText.FontWeight = FontWeight.Medium;
                    break;
            }
        }
    }
}
