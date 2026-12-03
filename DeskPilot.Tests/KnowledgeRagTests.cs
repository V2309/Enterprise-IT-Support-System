using System.Linq;
using DeskPilot.Server.Services.Knowledge;
using Xunit;

namespace DeskPilot.Tests;

public class KnowledgeRagTests
{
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
    public void TextChunker_ComputeCosineSimilarity_ReturnsExpectedScores()
    {
        float[] v1 = { 1f, 0f, 0f };
        float[] v2 = { 1f, 0f, 0f };
        float[] v3 = { 0f, 1f, 0f };

        Assert.Equal(1.0, TextChunker.ComputeCosineSimilarity(v1, v2), precision: 5);
        Assert.Equal(0.0, TextChunker.ComputeCosineSimilarity(v1, v3), precision: 5);
        Assert.Equal(0.0, TextChunker.ComputeCosineSimilarity(v1, new float[] { 1f, 2f }), precision: 5);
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
}
