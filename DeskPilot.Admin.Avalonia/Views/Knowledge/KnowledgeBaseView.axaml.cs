using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using DeskPilot.Admin.Avalonia.Services;
using DeskPilot.Admin.Avalonia.ViewModels;
using DeskPilot.Admin.Avalonia.Views.Knowledge;
using DeskPilot.Admin.Avalonia.Views.Knowledge.Dialogs;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.Views;

public partial class KnowledgeBaseView : UserControl
{
    private static readonly IBrush StatusReadyBrush = Brush.Parse("#16A34A");
    private static readonly IBrush StatusThinkingBrush = Brush.Parse("#4F46E5");

    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    private RagChatMode _selectedMode = RagChatMode.HybridStandard;
    private bool _isSending;
    private bool _userScrolledUp;
    private int _conversationVersion;
    private CancellationTokenSource? _activeStreamCts;
    private readonly List<KnowledgeChatTurnDto> _chatHistory = new();

    public KnowledgeBaseView()
    {
        InitializeComponent();

        // Intercept Enter (send) vs Shift+Enter (newline) before TextBox consumes Enter
        TxtRagComposer.AddHandler(InputElement.KeyDownEvent, TxtRagComposer_KeyDown, RoutingStrategies.Tunnel);

        AttachedToVisualTree += async (_, _) =>
        {
            if (ViewModel != null && ViewModel.KnowledgeArticles.Count == 0)
            {
                await ViewModel.LoadKnowledgeArticlesAsync();
            }
        };
    }

    // =========================================================================
    // SEGMENTED WORKSPACE TABS (ASSISTANT CHAT vs SOP DOCUMENT LIBRARY)
    // =========================================================================

    private void BtnTabAssistant_Click(object? sender, RoutedEventArgs e) => SetActiveWorkspaceTab(showAssistant: true);

    private void BtnTabDocuments_Click(object? sender, RoutedEventArgs e) => SetActiveWorkspaceTab(showAssistant: false);

    private void SetActiveWorkspaceTab(bool showAssistant)
    {
        RagAssistantWorkspace.IsVisible = showAssistant;
        SopDocumentsWorkspace.IsVisible = !showAssistant;

        BtnTabAssistant.Classes.Clear();
        BtnTabAssistant.Classes.Add(showAssistant ? "segTabActive" : "segTab");

        BtnTabDocuments.Classes.Clear();
        BtnTabDocuments.Classes.Add(!showAssistant ? "segTabActive" : "segTab");

        if (showAssistant)
        {
            TxtRagComposer.Focus();
        }
    }

    // =========================================================================
    // KNOWLEDGE BASE DOCUMENT MANAGEMENT
    // =========================================================================

    private string? GetSelectedFilterCategory()
    {
        if (CmbFilterCategory?.SelectedItem is ComboBoxItem item && item.Tag is string tag && tag != "All")
        {
            return tag;
        }
        return null;
    }

    private async Task ReloadFilteredAsync()
    {
        if (ViewModel == null) return;
        await ViewModel.LoadKnowledgeArticlesAsync(
            category: GetSelectedFilterCategory(),
            search: TxtSearch?.Text?.Trim());
    }

    private async void BtnRefresh_Click(object? sender, RoutedEventArgs e) => await ReloadFilteredAsync();

    private async void TxtSearch_TextChanged(object? sender, TextChangedEventArgs e) => await ReloadFilteredAsync();

    private async void CmbFilterCategory_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) await ReloadFilteredAsync();
    }

    private void BtnAddArticle_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        ModalDialogService.ShowCustomModal(new KnowledgeEditDialog(ViewModel));
    }

    private void BtnPreviewArticle_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is Button { DataContext: KnowledgeArticleDto article })
        {
            var syntheticHit = new KnowledgeSearchHitDto
            {
                ArticleId = article.Id,
                Title = article.Title,
                Category = article.Category,
                Snippet = article.ContentPreview,
                ChunkIndex = 0,
                MatchMode = article.HasEmbeddings ? "Hybrid" : "Keyword"
            };
            ModalDialogService.ShowCustomModal(new KnowledgePreviewDialog(ViewModel, syntheticHit, article));
        }
    }

    private void BtnEdit_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is Button { DataContext: KnowledgeArticleDto article })
        {
            ModalDialogService.ShowCustomModal(new KnowledgeEditDialog(ViewModel, article));
        }
    }

    private async void BtnDelete_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        if (sender is not Button { DataContext: KnowledgeArticleDto article }) return;

        bool ok = await ModalDialogService.ShowConfirmAsync(
            "Xóa Tài Liệu Kiến Thức",
            $"Bạn có chắc chắn muốn xóa tài liệu \"{article.Title}\" khỏi Kho Kiến thức RAG không?",
            "Xóa", "Hủy");

        if (!ok) return;

        var (success, error) = await ViewModel.DeleteKnowledgeArticleAsync(article.Id);
        if (!success)
        {
            await ModalDialogService.ShowErrorAsync("Không Thể Xóa", error ?? "Lỗi không xác định.");
        }
    }

    private async void BtnImportFile_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel == null) return;
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Chọn file tài liệu Markdown (.md) hoặc Văn bản (.txt)",
            AllowMultiple = true,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Tài liệu văn bản / Markdown") { Patterns = new[] { "*.md", "*.txt" } }
            }
        });

        if (files.Count == 0) return;

        int imported = 0;
        foreach (var file in files)
        {
            try
            {
                await using var stream = await file.OpenReadAsync();
                using var reader = new StreamReader(stream);
                var content = (await reader.ReadToEndAsync()).Trim();
                if (string.IsNullOrWhiteSpace(content)) continue;

                var title = ExtractTitleFromMarkdown(content, Path.GetFileNameWithoutExtension(file.Name));
                var req = new KnowledgeArticleUpsertRequest
                {
                    Title = title,
                    Category = "General",
                    Tags = $"{title}, {Path.GetFileNameWithoutExtension(file.Name).Replace('-', ' ').Replace('_', ' ')}",
                    Content = content,
                    Author = ViewModel.IsAuthenticated ? ViewModel.CurrentUserDisplayName : Environment.UserName,
                    IsActive = true
                };

                var (ok, _) = await ViewModel.SaveKnowledgeArticleAsync(null, req);
                if (ok) imported++;
            }
            catch
            {
                // Bỏ qua file đọc lỗi
            }
        }

        await ModalDialogService.ShowSuccessAsync(
            "Import Tài Liệu RAG",
            $"Đã nhập và lập chỉ mục thành công {imported}/{files.Count} tài liệu vào Kho Kiến thức IT.");
    }

    // =========================================================================
    // MULTI-TURN EDITORIAL RAG AI CHATBOT
    // =========================================================================

    private void TxtRagComposer_TextChanged(object? sender, TextChangedEventArgs e)
    {
        UpdateSendButtonState();
    }

    private void TxtRagComposer_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            _ = SendFromComposerAsync();
        }
    }

    private async void BtnSendRag_Click(object? sender, RoutedEventArgs e)
    {
        await SendFromComposerAsync();
    }

    private void BtnStopRag_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            _activeStreamCts?.Cancel();
        }
        catch
        {
            // Ignore already disposed CTS
        }
    }

    private async void BtnQuickPrompt_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string prompt } && !string.IsNullOrWhiteSpace(prompt))
        {
            await SubmitQuestionAsync(prompt);
        }
    }

    private void BtnNewChat_Click(object? sender, RoutedEventArgs e)
    {
        try { _activeStreamCts?.Cancel(); } catch { }
        _conversationVersion++;
        _isSending = false;
        _userScrolledUp = false;
        _chatHistory.Clear();

        ChatMessagesPanel.Children.Clear();
        ChatMessagesPanel.IsVisible = false;
        ChatWelcomeState.IsVisible = true;
        ScrollBottomPillHost.IsVisible = false;

        SetHeaderStatus(isThinking: false, "Sẵn sàng");
        BtnStopRag.IsVisible = false;
        BtnSendRag.IsVisible = true;
        UpdateSendButtonState();
        TxtRagComposer.Focus();
    }

    private void ChatScrollViewer_ScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (!ChatMessagesPanel.IsVisible)
        {
            ScrollBottomPillHost.IsVisible = false;
            return;
        }

        double maxOffset = Math.Max(0, ChatScrollViewer.Extent.Height - ChatScrollViewer.Viewport.Height);
        double distanceFromBottom = maxOffset - ChatScrollViewer.Offset.Y;
        _userScrolledUp = distanceFromBottom > 90;
        ScrollBottomPillHost.IsVisible = _userScrolledUp;
    }

    private void BtnScrollToBottom_Click(object? sender, RoutedEventArgs e)
    {
        _userScrolledUp = false;
        ScrollBottomPillHost.IsVisible = false;
        ScrollChatToEnd(force: true);
    }

    private void MenuRagMode_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string modeTag }) return;

        switch (modeTag)
        {
            case "HybridDeep":
                _selectedMode = RagChatMode.HybridDeep;
                TxtRagModeIcon.Text = "✦";
                TxtRagModeLabel.Text = "Hybrid RAG (Chuyên sâu • Top 8)";
                break;

            case "SearchOnly":
                _selectedMode = RagChatMode.SearchOnly;
                TxtRagModeIcon.Text = "⌕";
                TxtRagModeLabel.Text = "Chỉ tìm tài liệu";
                break;

            default:
                _selectedMode = RagChatMode.HybridStandard;
                TxtRagModeIcon.Text = "✦";
                TxtRagModeLabel.Text = "Hybrid RAG";
                break;
        }
    }

    private async Task OpenCitationPreviewAsync(KnowledgeSearchHitDto hit)
    {
        if (ViewModel == null || hit.ArticleId == Guid.Empty) return;
        var article = await ViewModel.GetKnowledgeArticleForPreviewAsync(hit.ArticleId);
        ModalDialogService.ShowCustomModal(new KnowledgePreviewDialog(ViewModel, hit, article));
    }

    private async Task SendFromComposerAsync()
    {
        var query = TxtRagComposer.Text?.Trim();
        if (string.IsNullOrWhiteSpace(query) || _isSending) return;

        TxtRagComposer.Text = string.Empty;
        await SubmitQuestionAsync(query);
    }

    private async Task SubmitQuestionAsync(string query, bool appendUserBubble = true)
    {
        if (ViewModel == null || _isSending || string.IsNullOrWhiteSpace(query)) return;

        _isSending = true;
        _userScrolledUp = false;
        ScrollBottomPillHost.IsVisible = false;

        int convVersion = _conversationVersion;
        var activeMode = _selectedMode;

        using var streamCts = new CancellationTokenSource();
        _activeStreamCts = streamCts;

        ChatWelcomeState.IsVisible = false;
        ChatMessagesPanel.IsVisible = true;

        // 1. Append User Bubble (skipped on Regenerate when replacing the previous assistant turn)
        if (appendUserBubble)
        {
            ChatMessagesPanel.Children.Add(RagChatBubbleFactory.BuildUserBubble(query, DateTime.Now));
        }

        // 2. Append Assistant Turn with Live Thinking Accordion, Citation Quick-Preview & Regenerate
        RagChatBubbleFactory.RagAssistantTurnView? assistantTurn = null;
        assistantTurn = RagChatBubbleFactory.BuildAssistantTurn(
            activeMode,
            CopyTextToClipboardAsync,
            OpenCitationPreviewAsync,
            async () =>
            {
                if (_isSending || assistantTurn == null) return;
                ChatMessagesPanel.Children.Remove(assistantTurn.Root);
                TrimTrailingHistoryPairIfMatches(query);
                await SubmitQuestionAsync(query, appendUserBubble: false);
            });

        ChatMessagesPanel.Children.Add(assistantTurn.Root);
        ScrollChatToEnd(force: true);

        // Toggle Stop button in composer while generating
        BtnSendRag.IsVisible = false;
        BtnStopRag.IsVisible = true;
        UpdateSendButtonState();
        SetHeaderStatus(isThinking: true, "Đang suy luận... 0.0s");

        var sw = Stopwatch.StartNew();
        var thinkingTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        thinkingTimer.Tick += (_, _) =>
        {
            if (convVersion != _conversationVersion)
            {
                thinkingTimer.Stop();
                return;
            }

            double sec = sw.Elapsed.TotalSeconds;
            assistantTurn.UpdateThinkingProgress(sec);
            SetHeaderStatus(isThinking: true, $"Đang suy luận... {sec:0.0}s");
        };
        thinkingTimer.Start();

        try
        {
            if (activeMode == RagChatMode.SearchOnly)
            {
                var hits = await ViewModel.SearchKnowledgeRagAsync(query, topK: 6);
                sw.Stop();
                if (convVersion != _conversationVersion) return;

                string summary = hits.Count > 0
                    ? $"Đã tìm thấy **{hits.Count} đoạn tài liệu** phù hợp nhất trong Kho Kiến thức IT nội bộ cho truy vấn của bạn. Bấm vào từng thẻ bên dưới để đọc toàn bộ bài SOP."
                    : "Không tìm thấy tài liệu nào khớp với từ khóa này trong Kho Kiến thức IT. Bạn có thể thử diễn đạt lại câu hỏi hoặc import thêm tài liệu SOP.";

                var traceLogs = new List<string>
                {
                    "[Mode] SearchOnly (Okapi BM25 + Semantic Vector, TopK=6, 0 LLM Token)",
                    $"[Query] \"{query}\"",
                    $"[Result] {hits.Count} đoạn tài liệu khớp • {sw.ElapsedMilliseconds} ms"
                };

                assistantTurn.CompleteWithSuccess(
                    answerMarkdown: summary,
                    citations: hits,
                    pipelineLogs: traceLogs,
                    modelLabel: "Chỉ tìm tài liệu • Top 6",
                    elapsedSeconds: sw.Elapsed.TotalSeconds,
                    latencyMs: sw.ElapsedMilliseconds);
            }
            else
            {
                int topK = activeMode == RagChatMode.HybridDeep ? 8 : 4;
                var historySnapshot = _chatHistory.Count > 0
                    ? new List<KnowledgeChatTurnDto>(_chatHistory)
                    : null;

                var (success, error, response) = await ViewModel.AskKnowledgeRagStreamAsync(
                    query,
                    topK,
                    historySnapshot,
                    delta => Dispatcher.UIThread.Post(() =>
                    {
                        if (convVersion != _conversationVersion || streamCts.IsCancellationRequested) return;
                        assistantTurn.AppendStreamDelta(delta);
                        SetHeaderStatus(isThinking: true, "Đang trả lời trực tiếp...");
                        ScrollChatToEnd(force: false);
                    }),
                    streamCts.Token);

                sw.Stop();
                if (convVersion != _conversationVersion) return;

                if (streamCts.IsCancellationRequested)
                {
                    assistantTurn.CompleteStopped(sw.Elapsed.TotalSeconds);
                    if (!string.IsNullOrWhiteSpace(assistantTurn.CurrentText))
                    {
                        AppendHistoryPair(query, assistantTurn.CurrentText);
                    }
                }
                else if (!success || response == null)
                {
                    assistantTurn.CompleteWithError(
                        error ?? "Không nhận được phản hồi từ máy chủ RAG.",
                        sw.Elapsed.TotalSeconds);
                }
                else
                {
                    AppendHistoryPair(query, response.Answer);

                    string modePrefix = !string.IsNullOrWhiteSpace(response.PipelineMode) &&
                                        response.PipelineMode.Contains("Tavily", StringComparison.OrdinalIgnoreCase)
                        ? "🌐 Tavily Web"
                        : (activeMode == RagChatMode.HybridDeep
                            ? "Hybrid RAG (Top 8)"
                            : "Hybrid RAG");
                    string modelLabel = string.IsNullOrWhiteSpace(response.ModelUsed)
                        ? modePrefix
                        : $"{modePrefix} • {response.ModelUsed}";

                    assistantTurn.CompleteWithSuccess(
                        answerMarkdown: response.Answer,
                        citations: response.Citations,
                        pipelineLogs: response.PipelineLogs,
                        modelLabel: modelLabel,
                        elapsedSeconds: sw.Elapsed.TotalSeconds,
                        latencyMs: response.LatencyMs);
                }
            }

            ScrollChatToEnd(force: false);
        }
        catch (OperationCanceledException) when (streamCts.IsCancellationRequested)
        {
            sw.Stop();
            if (convVersion != _conversationVersion) return;
            assistantTurn.CompleteStopped(sw.Elapsed.TotalSeconds);
            if (!string.IsNullOrWhiteSpace(assistantTurn.CurrentText))
            {
                AppendHistoryPair(query, assistantTurn.CurrentText);
            }
        }
        catch (Exception ex)
        {
            sw.Stop();
            if (convVersion != _conversationVersion) return;
            assistantTurn.CompleteWithError(ex.Message, sw.Elapsed.TotalSeconds);
            ScrollChatToEnd(force: false);
        }
        finally
        {
            thinkingTimer.Stop();
            if (ReferenceEquals(_activeStreamCts, streamCts))
            {
                _activeStreamCts = null;
            }
            if (convVersion == _conversationVersion)
            {
                _isSending = false;
                BtnStopRag.IsVisible = false;
                BtnSendRag.IsVisible = true;
                SetHeaderStatus(isThinking: false, "Sẵn sàng");
                UpdateSendButtonState();
            }
        }
    }

    private void AppendHistoryPair(string userQuery, string assistantReply)
    {
        _chatHistory.Add(new KnowledgeChatTurnDto { Role = "user", Content = userQuery });
        _chatHistory.Add(new KnowledgeChatTurnDto { Role = "assistant", Content = assistantReply });
        if (_chatHistory.Count > 20)
        {
            _chatHistory.RemoveRange(0, _chatHistory.Count - 20);
        }
    }

    private void TrimTrailingHistoryPairIfMatches(string userQuery)
    {
        if (_chatHistory.Count >= 2 &&
            _chatHistory[^2].Role == "user" &&
            string.Equals(_chatHistory[^2].Content, userQuery, StringComparison.Ordinal))
        {
            _chatHistory.RemoveRange(_chatHistory.Count - 2, 2);
        }
    }

    private void UpdateSendButtonState()
    {
        if (BtnSendRag == null || TxtRagComposer == null) return;
        BtnSendRag.IsEnabled = !_isSending && !string.IsNullOrWhiteSpace(TxtRagComposer.Text);
    }

    private void SetHeaderStatus(bool isThinking, string text)
    {
        RagStatusDot.Fill = isThinking ? StatusThinkingBrush : StatusReadyBrush;
        TxtRagStatus.Text = text;
    }

    private void ScrollChatToEnd(bool force)
    {
        if (!force && _userScrolledUp) return;
        Dispatcher.UIThread.Post(() => ChatScrollViewer.ScrollToEnd(), DispatcherPriority.Background);
    }

    private async Task CopyTextToClipboardAsync(string text)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null)
        {
            await clipboard.SetTextAsync(text);
        }
    }

    private static string ExtractTitleFromMarkdown(string content, string fallback)
    {
        using var reader = new StringReader(content);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                var heading = trimmed[2..].Trim();
                if (heading.Length > 0) return heading;
            }
            if (trimmed.Length > 0) break;
        }
        return fallback;
    }
}
