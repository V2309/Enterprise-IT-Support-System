using System;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DeskPilot.Tests;

public class CsatServiceTests
{
    private static AppDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"csat_test_{Guid.NewGuid():N}")
            .Options;
        return new AppDbContext(options);
    }

    [Fact]
    public async Task RateTicketAsync_RequiresResolvedStatus_AndMatchingMachine()
    {
        await using var db = CreateInMemoryDb();
        var service = new TicketService(db, NullLogger<TicketService>.Instance);

        var created = await service.CreateAsync("PC-KT-01", "lan.nguyen", "Kẹt máy in");

        // Chưa đóng -> không cho đánh giá
        var unclosed = await service.RateTicketAsync(created.Id, "PC-KT-01", 5, "Tốt", "IT");
        Assert.Null(unclosed);

        // Đóng phiếu
        await service.ResolveAsync(created.Id, "IT Admin");

        // Sai máy -> từ chối
        var wrongMachine = await service.RateTicketAsync(created.Id, "PC-OTHER", 5, "Tốt", "IT");
        Assert.Null(wrongMachine);

        // Đúng máy + đã đóng -> lưu thành công
        var rated = await service.RateTicketAsync(created.Id, "PC-KT-01", 5, "Xử lý rất nhanh!", "IT");
        Assert.NotNull(rated);
        Assert.Equal(5, rated!.SatisfactionRating);
        Assert.Equal("IT", rated.SatisfactionTarget);
        Assert.Equal("Xử lý rất nhanh!", rated.SatisfactionComment);
        Assert.NotNull(rated.RatedAt);
    }

    [Fact]
    public async Task GetCsatSummaryAsync_ComputesOverallItAndAiAverages()
    {
        await using var db = CreateInMemoryDb();
        var service = new TicketService(db, NullLogger<TicketService>.Instance);

        var t1 = await service.CreateAsync("PC-01", "user1", "Lỗi mạng");
        var t2 = await service.CreateAsync("PC-02", "user2", "Lỗi máy in");
        var t3 = await service.CreateAsync("PC-03", "user3", "Máy chậm");

        await service.ResolveAsync(t1.Id, "IT Admin");
        await service.ResolveAsync(t2.Id, "IT Admin");
        await service.ResolveAsync(t3.Id, "IT Admin");

        await service.RateTicketAsync(t1.Id, "PC-01", 5, "Tuyệt vời", "IT");
        await service.RateTicketAsync(t2.Id, "PC-02", 4, "AI hướng dẫn tốt", "AI");
        await service.RateTicketAsync(t3.Id, "PC-03", 3, "Ổn", "Both");

        var summary = await service.GetCsatSummaryAsync(30);

        Assert.Equal(3, summary.TotalRatedTickets);
        Assert.Equal(4.0, summary.AverageRating);
        Assert.Equal(4.0, summary.ItAverageRating); // (5 + 3) / 2
        Assert.Equal(3.5, summary.AiAverageRating); // (4 + 3) / 2
        Assert.Equal(1, summary.FiveStarCount);
        Assert.Equal(1, summary.FourStarCount);
        Assert.Equal(1, summary.ThreeStarCount);
        Assert.Equal(3, summary.RecentRatings.Count);
    }

    [Fact]
    public async Task RateTicketAsync_ThrowsOnOutOfRangeRating()
    {
        await using var db = CreateInMemoryDb();
        var service = new TicketService(db, NullLogger<TicketService>.Instance);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.RateTicketAsync(1, "PC-01", 0));

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            service.RateTicketAsync(1, "PC-01", 6));
    }
}
