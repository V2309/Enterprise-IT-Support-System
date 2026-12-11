using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Services.Agent;
using DeskPilot.Server.Services.Knowledge;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DeskPilot.Tests;

public class KnowledgeRagTests
{
    private static AppDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"rag_test_{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(opts);
    }

    [Fact]
    public void TextChunker_Chunk_SplitsLongDocumentIntoBoundedChunks()
    {
        var para1 = new string('A', 400);
        var para2 = new string('B', 400);
        var para3 = new string('C', 400);
        var doc = $"{para1}\n\n{para2}\n\n{para3}";

        var chunks = TextChunker.Chunk(doc, maxChars: 650, overlapChars: 80);

        Assert.True(chunks.Count >= 2);
        Assert.Contains(chunks, c => c.Contains("AAAA"));
        Assert.Contains(chunks, c => c.Contains("CCCC"));
    }

    [Fact]
    public void TextChunker_ChunkWithHeadings_PreservesSectionBreadcrumbOnDeepChunks()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Sổ tay VPN Toàn Công Ty");
        sb.AppendLine();
        sb.AppendLine("## 1. Cài đặt cơ bản");
        sb.AppendLine(new string('x', 500));
        sb.AppendLine();
        sb.AppendLine("## 2. Khắc phục sự cố nâng cao");
        sb.AppendLine("### Lỗi kẹt ở 98% FortiClient");
        sb.AppendLine(new string('y', 520));
        sb.AppendLine();
        sb.AppendLine("Bước cuối cùng: chạy lệnh ipconfig /flushdns và đặt DNS nội bộ 10.20.30.40 rồi kết nối lại.");

        var chunks = TextChunker.ChunkWithHeadings(sb.ToString(), maxChars: 450, overlapChars: 60);

        var lastChunk = chunks.Last();
        Assert.Contains("10.20.30.40", lastChunk);
        Assert.Contains("[Mục: Sổ tay VPN Toàn Công Ty > 2. Khắc phục sự cố nâng cao > Lỗi kẹt ở 98% FortiClient]", lastChunk);
    }

    [Fact]
    public void TextChunker_RemoveDiacriticsAndTokenize_HandlesVietnamese()
    {
        var clean = TextChunker.RemoveDiacritics("Hướng dẫn cài Đặt Máy in tầng 3");
        Assert.Equal("huong dan cai dat may in tang 3", clean);

        var tokens = TextChunker.Tokenize("Cách kết nối máy in tầng 3 là sao?");
        Assert.Contains("may", tokens);
        Assert.Contains("in", tokens);
        Assert.Contains("tang", tokens);
        Assert.DoesNotContain("la", tokens);
        Assert.DoesNotContain("sao", tokens);
    }

    [Fact]
    public void TextChunker_ComputeCosineSimilarity_And_NormalizedDotProduct_Match()
    {
        float[] v1 = { 3f, 4f, 0f };
        float[] v2 = { 3f, 4f, 0f };
        float[] v3 = { 0f, 0f, 5f };

        Assert.Equal(1.0, TextChunker.ComputeCosineSimilarity(v1, v2), precision: 5);
        Assert.Equal(0.0, TextChunker.ComputeCosineSimilarity(v1, v3), precision: 5);
        Assert.Equal(0.0, TextChunker.ComputeCosineSimilarity(v1, new float[] { 1f, 2f }), precision: 5);

        var n1 = TextChunker.NormalizeL2(v1)!;
        var n2 = TextChunker.NormalizeL2(v2)!;
        var n3 = TextChunker.NormalizeL2(v3)!;
        Assert.Equal(1.0, TextChunker.ComputeNormalizedDotProduct(n1, n2), precision: 5);
        Assert.Equal(0.0, TextChunker.ComputeNormalizedDotProduct(n1, n3), precision: 5);
    }

    [Fact]
    public void TextChunker_ComputeKeywordScore_RanksRelevantVietnameseSopHigher()
    {
        var query = "cach ket noi may in tang 3";
        var tokens = TextChunker.Tokenize(query);
        var normQuery = TextChunker.RemoveDiacritics(query);

        double printerScore = TextChunker.ComputeKeywordScore(
            tokens,
            normQuery,
            "Hướng dẫn kết nối máy in tầng 3",
            "may in, tang 3, hp laserjet",
            "Mở Control Panel -> Add Printer -> nhập IP 192.168.1.50 để kết nối máy in tầng 3.");

        double vpnScore = TextChunker.ComputeKeywordScore(
            tokens,
            normQuery,
            "Quy trình cài đặt VPN công ty",
            "vpn, forticlient, mang",
            "Tải FortiClient VPN và đăng nhập bằng tài khoản email nội bộ.");

        Assert.True(printerScore > 0.5, $"Expected high score for printer SOP, got {printerScore}");
        Assert.True(printerScore > vpnScore * 3);
    }

    [Fact]
    public async Task KnowledgeSearchIndex_ScalesTo120Documents_WithBm25IdfPrecisionAndFastLatency()
    {
        using var db = CreateInMemoryDb();
        var index = new KnowledgeSearchIndex();
        Guid targetArticleId = Guid.Empty;

        // Nạp 120 tài liệu SOP (mỗi bài 4 đoạn = 480 chunks) đều chứa các từ chung "hướng dẫn cài đặt cấu hình hệ thống công ty"
        for (int doc = 0; doc < 120; doc++)
        {
            var artId = Guid.NewGuid();
            bool isTarget = doc == 87;
            if (isTarget) targetArticleId = artId;

            var article = new KnowledgeArticle
            {
                Id = artId,
                Title = isTarget
                    ? "Hướng dẫn cài đặt và sửa lỗi máy in HP M404dn phòng Kế toán"
                    : $"Hướng dẫn cài đặt cấu hình hệ thống nội bộ phân hệ số {doc}",
                Category = isTarget ? "Printer" : "General",
                Tags = isTarget ? "may in, m404dn, 0x80070709" : $"sop, huong dan, phan he {doc}",
                Content = "Nội dung SOP mẫu",
                IsActive = true
            };
            db.KnowledgeArticles.Add(article);

            for (int c = 0; c < 4; c++)
            {
                string body = (isTarget && c == 3)
                    ? "Khi gặp mã lỗi 0x80070709 trên máy in M404dn, mở Registry hoặc kết nối qua IP 192.168.50.88 để khắc phục triệt để."
                    : $"Đoạn {c}: Tài liệu hướng dẫn cài đặt cấu hình phần mềm tiêu chuẩn cho nhân viên văn phòng công ty.";

                var vec = new float[GeminiHttpClient.EmbeddingDimensions];
                vec[0] = (isTarget && c == 3) ? 0.9f : 0.1f;
                vec[1] = (isTarget && c == 3) ? 0.1f : 0.9f;
                vec[2] = (isTarget && c == 3) ? 0.0f : 0.1f;

                db.KnowledgeChunks.Add(new KnowledgeChunk
                {
                    Id = Guid.NewGuid(),
                    ArticleId = artId,
                    ChunkIndex = c,
                    Content = body,
                    EmbeddingJson = JsonSerializer.Serialize(vec),
                    EmbeddingModel = GeminiHttpClient.EmbeddingModelId
                });
            }
        }

        await db.SaveChangesAsync();
        await index.EnsureWarmAsync(db);

        var queryVec = new float[GeminiHttpClient.EmbeddingDimensions];
        queryVec[0] = 0.88f;
        queryVec[1] = 0.12f;
        var stats = await index.SearchAsync(
            db,
            "hướng dẫn sửa lỗi 0x80070709 máy in M404dn",
            queryVec,
            topK: 4,
            minScore: 0.20);

        Assert.Equal(120, stats.ScannedArticles);
        Assert.Equal(480, stats.ScannedChunks);
        Assert.NotEmpty(stats.Hits);
        Assert.Equal(targetArticleId, stats.Hits[0].ArticleId);
        Assert.Equal(3, stats.Hits[0].ChunkIndex);
        Assert.True(stats.SearchElapsedMs < 50, $"Expected fast in-memory search, got {stats.SearchElapsedMs} ms");
    }

    [Fact]
    public async Task KnowledgeSearchIndex_ExpandChunkWindow_ExtractsDeepMatchedSectionWithinTokenBudget()
    {
        using var db = CreateInMemoryDb();
        var index = new KnowledgeSearchIndex();

        // Tạo 1 tài liệu rất dài (> 10.000 ký tự, > 15 chunks), đáp án nằm tận ở đoạn cuối cùng
        var sb = new StringBuilder();
        sb.AppendLine("# Cẩm nang Hạ tầng Mạng Doanh Nghiệp");
        sb.AppendLine();
        for (int s = 1; s <= 14; s++)
        {
            sb.AppendLine($"## Phần {s}: Quy chuẩn cáp mạng tầng {s}");
            sb.AppendLine($"Mô tả kỹ thuật chi tiết cho tủ rack tầng {s}. " + new string('a', 620));
            sb.AppendLine();
        }
        sb.AppendLine("## Phần 15: Khôi phục khẩn cấp cổng VPN Backup");
        sb.AppendLine("Khi đường truyền chính đứt cáp, chuyển FortiClient sang cổng dự phòng vpn-dr.deskpilot.vn port 10443.");
        sb.AppendLine();
        sb.AppendLine("Sau khi đổi sang cổng 10443, xác thực bằng mã OTP phần cứng để hoàn tất kết nối dự phòng.");

        var fullDoc = sb.ToString();
        Assert.True(fullDoc.Length > 9000);

        var artId = Guid.NewGuid();
        var pieces = TextChunker.ChunkWithHeadings(fullDoc, maxChars: 600, overlapChars: 80);
        Assert.True(pieces.Count >= 14);

        db.KnowledgeArticles.Add(new KnowledgeArticle
        {
            Id = artId,
            Title = "Cẩm nang Hạ tầng Mạng Doanh Nghiệp",
            Category = "Network",
            Tags = "mang, vpn, backup",
            Content = fullDoc,
            IsActive = true
        });

        for (int i = 0; i < pieces.Count; i++)
        {
            db.KnowledgeChunks.Add(new KnowledgeChunk
            {
                Id = Guid.NewGuid(),
                ArticleId = artId,
                ChunkIndex = i,
                Content = pieces[i]
            });
        }
        await db.SaveChangesAsync();

        var stats = await index.SearchAsync(db, "cổng dự phòng vpn-dr.deskpilot.vn port 10443", queryVector: null, topK: 3);
        Assert.Single(stats.Hits);

        var hit = stats.Hits[0];
        Assert.True(hit.ChunkIndex >= 12, $"Expected deep chunk index >= 12, got {hit.ChunkIndex}");

        const int maxBudgetChars = 1800;
        var window = await index.ExpandChunkWindowAsync(db, artId, hit.ChunkIndex, maxBudgetChars, hit.Snippet);

        // Phải lấy đúng đoạn cuối chứa cổng 10443 + đoạn kế tiếp chứa OTP, KHÔNG lấy nhầm 2.500 ký tự đầu bài (Phần 1)
        Assert.Contains("vpn-dr.deskpilot.vn", window);
        Assert.Contains("10443", window);
        Assert.Contains("OTP phần cứng", window);
        Assert.DoesNotContain("Phần 1: Quy chuẩn cáp mạng tầng 1", window);
        Assert.True(window.Length <= maxBudgetChars + 5);
    }

    [Fact]
    public void KnowledgeSearchIndex_AnswerCache_ReturnsZeroTokenHitAndInvalidatesOnUpdate()
    {
        var index = new KnowledgeSearchIndex();
        var sample = new DeskPilot.Shared.DTO.KnowledgeAskResponseDto
        {
            Answer = "Kết nối Wi-Fi DeskPilot-Corp với WPA2-Enterprise.",
            ModelUsed = "gemini-2.5-flash",
            PipelineMode = "Internal RAG"
        };

        index.CacheAnswer("Quy định Wi-Fi công ty?", isDeepMode: false, sample);

        Assert.True(index.TryGetCachedAnswer("quy dinh wifi cong ty", isDeepMode: false, out var cached));
        Assert.NotNull(cached);
        Assert.Equal(sample.Answer, cached!.Answer);
        Assert.Contains("0 token", cached.ModelUsed);

        // Khi tài liệu được cập nhật (Invalidate), cache câu trả lời cũ phải tự động xóa sạch
        index.Invalidate();
        Assert.False(index.TryGetCachedAnswer("quy dinh wifi cong ty", isDeepMode: false, out _));
    }

    [Fact]
    public async Task KnowledgeSearchIndex_IgnoresMismatchedEmbeddingModelOrDimension_AndFallsBackToKeyword()
    {
        using var db = CreateInMemoryDb();
        var index = new KnowledgeSearchIndex();
        var artId = Guid.NewGuid();

        db.KnowledgeArticles.Add(new KnowledgeArticle
        {
            Id = artId,
            Title = "SOP Cấu hình VPN FortiClient",
            Category = "Network",
            Tags = "vpn, forticlient",
            Content = "Cổng VPN là vpn.deskpilot.local port 10443.",
            IsActive = true
        });

        // Vector cũ 1536 chiều của OpenAI (lệch model & chiều) phải bị bỏ qua, không làm hỏng tìm kiếm
        var legacyOpenAiVec = new float[1536];
        legacyOpenAiVec[0] = 1.0f;

        db.KnowledgeChunks.Add(new KnowledgeChunk
        {
            Id = Guid.NewGuid(),
            ArticleId = artId,
            ChunkIndex = 0,
            Content = "Cổng VPN là vpn.deskpilot.local port 10443.",
            EmbeddingJson = JsonSerializer.Serialize(legacyOpenAiVec),
            EmbeddingModel = "text-embedding-3-small@1536"
        });
        await db.SaveChangesAsync();

        Assert.False(await index.HasAnyEmbeddingsAsync(db));

        var queryVec = new float[GeminiHttpClient.EmbeddingDimensions];
        queryVec[0] = 1.0f;
        var stats = await index.SearchAsync(db, "port 10443 vpn.deskpilot.local", queryVec, topK: 3);

        Assert.Single(stats.Hits);
        Assert.Equal("Keyword", stats.Hits[0].MatchMode);
    }

    [Fact]
    public void BuildChunks_ReusesCurrentEmbeddingWhenContentHashUnchanged()
    {
        var article = new KnowledgeArticle
        {
            Id = Guid.NewGuid(),
            Title = "SOP Máy in",
            Tags = "printer",
            Content = "## Mục 1\nKết nối IP 192.168.10.55.\n\n" + new string('x', 650) + "\n\n## Mục 2\nThay mực HP 76A.",
            IsActive = true
        };

        var initial = KnowledgeBaseService.BuildChunks(article, previousChunks: null);
        Assert.True(initial.Count >= 2);

        // Giả lập background sync đã nhúng xong tất cả chunk với model chuẩn
        var dummyVec = JsonSerializer.Serialize(new float[GeminiHttpClient.EmbeddingDimensions]);
        foreach (var c in initial)
        {
            c.EmbeddingJson = dummyVec;
            c.EmbeddingModel = GeminiHttpClient.EmbeddingModelId;
        }

        // Sửa nhẹ đoạn cuối (Mục 2), giữ nguyên Mục 1
        article.Content = "## Mục 1\nKết nối IP 192.168.10.55.\n\n" + new string('x', 650) + "\n\n## Mục 2\nThay mực HP 76A hoặc gọi số nội bộ 104.";
        var updated = KnowledgeBaseService.BuildChunks(article, initial);

        Assert.True(KnowledgeEmbeddingText.HasCurrentEmbedding(updated[0]), "Đoạn không đổi phải tái sử dụng vector cũ (0 token embedding)");
        Assert.False(KnowledgeEmbeddingText.HasCurrentEmbedding(updated[^1]), "Đoạn vừa sửa phải để trống chờ nhúng mới");
    }

    [Fact]
    public void RagRelevance_BlocksInternalCompanySecretsFromTavily_ButAllowsGeneralItQuestions()
    {
        // Câu hỏi thông số / mật khẩu riêng công ty -> phải chặn không gửi ra Tavily Web Search
        Assert.True(RagRelevance.IsInternalCompanySpecificQuery("mật khẩu wifi phòng họp tầng 5 là gì"));
        Assert.True(RagRelevance.IsInternalCompanySpecificQuery("địa chỉ IP máy in phòng nhân sự công ty"));
        Assert.True(RagRelevance.IsInternalCompanySpecificQuery("port vpn nội bộ deskpilot"));

        // Câu hỏi kỹ thuật IT chung -> cho phép tra cứu Tavily nếu kho nội bộ không có
        Assert.False(RagRelevance.IsInternalCompanySpecificQuery("lỗi màn hình xanh 0x0000007E trên Windows 11"));
        Assert.False(RagRelevance.IsInternalCompanySpecificQuery("cách sửa lỗi Excel không mở được file xlsx"));
    }

    [Fact]
    public void RagRelevance_FilterAndPruneHits_DropsLowVectorNoiseAndKeepsSingleDominantHit()
    {
        var raw = new List<DeskPilot.Shared.DTO.KnowledgeSearchHitDto>
        {
            new() { Title = "Vector nhiễu điểm thấp", MatchMode = "Vector", Score = 0.31, Snippet = "Nhiễu" },
            new() { Title = "SOP Máy in Tầng 3", MatchMode = "Hybrid", Score = 0.78, Snippet = "IP 192.168.10.55" },
            new() { Title = "SOP Phụ ít liên quan", MatchMode = "Keyword", Score = 0.35, Snippet = "Bài phụ" }
        };

        var pruned = RagRelevance.FilterAndPruneHits(raw, maxCitations: 3, allowSingleDominantPruning: true);

        Assert.Single(pruned);
        Assert.Equal("SOP Máy in Tầng 3", pruned[0].Title);
    }
}
