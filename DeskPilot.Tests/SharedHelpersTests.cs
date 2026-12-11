using System;
using System.Collections.Generic;
using System.Linq;
using DeskPilot.Server.Services;
using DeskPilot.Shared;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Formatting;
using Xunit;

namespace DeskPilot.Tests;

public class SharedHelpersTests
{
    [Theory]
    [InlineData("RestartSpooler", "RestartSpooler")]
    [InlineData(" fixprint ", "RestartSpooler")]
    [InlineData("FlushDNS", "FlushDns")]
    [InlineData("cleartemp", "ClearTempFiles")]
    [InlineData("ClearTempFiles", "ClearTempFiles")]
    [InlineData("fixnetwork", "ResetNetwork")]
    [InlineData("ResetNetwork", "ResetNetwork")]
    [InlineData("KillProcess:4512:chrome", "KillProcess:4512:chrome")]
    [InlineData("killprocess:4512:chrome.exe", "KillProcess:4512:chrome")]
    [InlineData("KillProcess:4512", "KillProcess:4512")]
    [InlineData("KillProcess:888:lsass", null)]
    [InlineData("KillProcess:900:svchost.exe", null)]
    [InlineData("KillProcess:1200:DeskPilot.Client", null)]
    [InlineData("KillProcess:4:System", null)]
    [InlineData("KillProcess:0:notepad", null)]
    [InlineData("KillProcess:4512:chrome && calc", null)]
    [InlineData("rm -rf /", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void RemoteCommands_Normalize_EnforcesAllowlistAndProtectedProcesses(string? input, string? expected)
    {
        Assert.Equal(expected, RemoteCommands.Normalize(input));
    }

    [Fact]
    public void RemoteCommands_GetDisplayName_FormatsVietnameseLabels()
    {
        Assert.Equal("Dọn dẹp file tạm (%TEMP%)", RemoteCommands.GetDisplayName("ClearTempFiles"));
        Assert.Equal("Làm mới kết nối mạng", RemoteCommands.GetDisplayName("ResetNetwork"));
        Assert.Equal("Đóng tiến trình chrome (PID 4512)", RemoteCommands.GetDisplayName("KillProcess:4512:chrome"));
    }

    [Fact]
    public void MachineStateCache_ClonesTopProcessesAndClearsOnOffline()
    {
        var cache = new MachineStateCache();
        var original = new MachineStatusDto
        {
            MachineName = "PC-DEV-01",
            UserName = "an.huynh",
            CpuUsagePercent = 42,
            RamUsagePercent = 68,
            TopProcesses = new List<ProcessInfoDto>
            {
                new() { Pid = 5100, Name = "chrome", CpuPercent = 21.5, MemoryMB = 1420 }
            }
        };

        cache.Upsert(original);
        original.TopProcesses.Clear();

        var fetched = cache.GetByName("pc-dev-01");
        Assert.NotNull(fetched);
        Assert.Single(fetched!.TopProcesses);
        Assert.Equal("chrome", fetched.TopProcesses[0].Name);

        var timedOut = cache.MarkTimedOut(TimeSpan.FromMilliseconds(-10));
        Assert.Contains("PC-DEV-01", timedOut);

        var afterOffline = cache.GetByName("PC-DEV-01");
        Assert.NotNull(afterOffline);
        Assert.False(afterOffline!.IsOnline);
        Assert.Empty(afterOffline.TopProcesses);
    }

    [Fact]
    public void SimpleMarkdownParser_ParsesHeadingsBulletsBoldAndCode()
    {
        var md = "## Tình trạng\n- Máy **PC-01** chạy `FlushDns`\n\nXong.";
        var blocks = SimpleMarkdownParser.Parse(md);

        Assert.Equal(4, blocks.Count);
        Assert.Equal(MarkdownBlockKind.Heading, blocks[0].Kind);
        Assert.Equal(2, blocks[0].HeadingLevel);

        Assert.Equal(MarkdownBlockKind.Bullet, blocks[1].Kind);
        Assert.Contains(blocks[1].Inlines, s => s.Kind == MarkdownInlineKind.Bold && s.Text == "PC-01");
        Assert.Contains(blocks[1].Inlines, s => s.Kind == MarkdownInlineKind.Code && s.Text == "FlushDns");

        Assert.Equal(MarkdownBlockKind.Blank, blocks[2].Kind);
        Assert.Equal(MarkdownBlockKind.Paragraph, blocks[3].Kind);
        Assert.Equal("Xong.", blocks[3].Inlines.First().Text);
    }

    [Fact]
    public void SimpleMarkdownParser_ParsesNumberedStepsCodeBlocksQuotesAndRules()
    {
        var md =
            "1. Mở **FortiClient** và nhập `10443`\n" +
            "2. Chạy lệnh:\n" +
            "```powershell\n" +
            "ipconfig /flushdns\n" +
            "```\n" +
            "> Lưu ý: Tắt VPN cá nhân trước\n" +
            "---";

        var blocks = SimpleMarkdownParser.Parse(md);

        Assert.Equal(5, blocks.Count);
        Assert.Equal(MarkdownBlockKind.NumberedItem, blocks[0].Kind);
        Assert.Equal(1, blocks[0].ItemNumber);
        Assert.Contains(blocks[0].Inlines, s => s.Kind == MarkdownInlineKind.Code && s.Text == "10443");

        Assert.Equal(MarkdownBlockKind.NumberedItem, blocks[1].Kind);
        Assert.Equal(2, blocks[1].ItemNumber);

        Assert.Equal(MarkdownBlockKind.CodeBlock, blocks[2].Kind);
        Assert.Equal("powershell", blocks[2].CodeLanguage);
        Assert.Equal("ipconfig /flushdns", blocks[2].RawText);

        Assert.Equal(MarkdownBlockKind.Quote, blocks[3].Kind);
        Assert.Equal(MarkdownBlockKind.HorizontalRule, blocks[4].Kind);
    }
}
