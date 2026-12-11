using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Admin.Avalonia.ViewModels
{
    public partial class DashboardViewModel
    {
        public ObservableCollection<KnowledgeArticleDto> KnowledgeArticles { get; set; } = new();

        public async Task LoadKnowledgeArticlesAsync(string? category = null, bool? isActive = null, string? search = null)
        {
            try
            {
                var list = await _apiClient.Knowledge.GetArticlesAsync(category, isActive, search);
                Dispatcher.UIThread.Invoke(() =>
                {
                    KnowledgeArticles.Clear();
                    foreach (var item in list)
                    {
                        KnowledgeArticles.Add(item);
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Lỗi tải KnowledgeArticles: {ex.Message}");
            }
        }

        public async Task<(bool Success, string? Error)> SaveKnowledgeArticleAsync(Guid? id, KnowledgeArticleUpsertRequest req)
        {
            try
            {
                if (id.HasValue && id.Value != Guid.Empty)
                {
                    var res = await _apiClient.Knowledge.UpdateArticleAsync(id.Value, req);
                    if (res.Success && res.Data != null)
                    {
                        Dispatcher.UIThread.Invoke(() =>
                        {
                            var idx = KnowledgeArticles.ToList().FindIndex(x => x.Id == id.Value);
                            if (idx >= 0) KnowledgeArticles[idx] = res.Data;
                            else KnowledgeArticles.Insert(0, res.Data);
                        });
                        return (true, null);
                    }
                    return (false, res.ErrorMessage);
                }
                else
                {
                    var res = await _apiClient.Knowledge.CreateArticleAsync(req);
                    if (res.Success && res.Data != null)
                    {
                        Dispatcher.UIThread.Invoke(() => KnowledgeArticles.Insert(0, res.Data));
                        return (true, null);
                    }
                    return (false, res.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<(bool Success, string? Error)> DeleteKnowledgeArticleAsync(Guid id)
        {
            try
            {
                var res = await _apiClient.Knowledge.DeleteArticleAsync(id);
                if (res.Success)
                {
                    Dispatcher.UIThread.Invoke(() =>
                    {
                        var item = KnowledgeArticles.FirstOrDefault(x => x.Id == id);
                        if (item != null) KnowledgeArticles.Remove(item);
                    });
                    return (true, null);
                }
                return (false, res.ErrorMessage);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        public async Task<KnowledgeArticleDto?> GetKnowledgeArticleForPreviewAsync(Guid id)
        {
            if (id == Guid.Empty) return null;
            var cached = KnowledgeArticles.FirstOrDefault(x => x.Id == id);
            if (cached != null && !string.IsNullOrWhiteSpace(cached.Content))
            {
                return cached;
            }
            return await _apiClient.Knowledge.GetArticleByIdAsync(id);
        }

        public Task<List<KnowledgeSearchHitDto>> SearchKnowledgeRagAsync(string query, int topK = 3)
            => _apiClient.Knowledge.SearchAsync(query, topK);

        public Task<(bool Success, string? ErrorMessage, KnowledgeAskResponseDto? Data)> AskKnowledgeRagAsync(
            string query,
            int topK = 3,
            List<KnowledgeChatTurnDto>? history = null)
            => _apiClient.Knowledge.AskAsync(query, topK, history);

        public Task<(bool Success, string? ErrorMessage, KnowledgeAskResponseDto? Data)> AskKnowledgeRagStreamAsync(
            string query,
            int topK,
            List<KnowledgeChatTurnDto>? history,
            Action<string>? onDelta,
            System.Threading.CancellationToken ct = default)
            => _apiClient.Knowledge.AskStreamAsync(query, topK, history, onDelta, ct);
    }
}
