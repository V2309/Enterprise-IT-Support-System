using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models;
using DeskPilot.Server.Services.Knowledge;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Xunit.Abstractions;

namespace DeskPilot.Tests;

/// <summary>
/// Bộ đánh giá (eval) chất lượng truy xuất RAG chạy offline (keyword-only, 0 token):
/// đo Recall@3, MRR cho câu hỏi trong phạm vi và tỉ lệ từ chối đúng cho câu hỏi ngoài phạm vi.
/// Dùng làm "lưới an toàn" để mọi tinh chỉnh tokenizer/ngưỡng không làm chất lượng tệ đi.
/// </summary>
public class KnowledgeRagEvalTests
{
    private readonly ITestOutputHelper _output;

    public KnowledgeRagEvalTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private const string Vpn = "vpn";
    private const string Printer = "printer";
    private const string Wifi = "wifi";
    private const string None = "";

    // (Câu hỏi, khóa tài liệu kỳ vọng; rỗng = ngoài phạm vi, phải bị từ chối)
    private static readonly (string Query, string Expected)[] EvalSet =
    {
        // VPN
        ("Cách cài FortiClient VPN để làm việc ở nhà", Vpn),
        ("vpn bi dung o 98% phai lam sao", Vpn),
        ("địa chỉ remote gateway của vpn là gì", Vpn),
        ("port vpn bao nhieu", Vpn),
        ("nhập sai mật khẩu vpn 3 lần bị khóa tài khoản", Vpn),
        ("đã kết nối vpn nhưng không vào được phần mềm kế toán", Vpn),
        ("mã xác thực MFA Microsoft Authenticator", Vpn),
        // Printer
        ("kết nối máy in tầng 3", Printer),
        ("ip may in ke toan", Printer),
        ("máy in bị kẹt giấy phải làm sao", Printer),
        ("hàng đợi in bị treo documents pending", Printer),
        ("máy in đèn cam nhấp nháy hết mực", Printer),
        ("add printer bằng địa chỉ IP trên win 11", Printer),
        ("hop muc HP 76A", Printer),
        // Wi-Fi & mượn thiết bị
        ("mật khẩu wifi khách", Wifi),
        ("pass wifi phong hop tang 4", Wifi),
        ("Wi-Fi DeskPilot-Corp đăng nhập thế nào", Wifi),
        ("mượn laptop tối đa bao nhiêu ngày", Wifi),
        ("muốn gia hạn phiếu mượn thiết bị", Wifi),
        ("làm rơi vỡ thiết bị đang mượn thì báo ai", Wifi),
        // Ngoài phạm vi (phải từ chối → chuyển Tavily/trả lời không trích dẫn)
        ("cách nấu phở bò ngon", None),
        ("giá bitcoin hôm nay", None),
        ("thời tiết hà nội ngày mai", None),
        ("công thức vlookup trong excel", None),
        ("cài docker trên ubuntu", None),
    };

    // Tài liệu gây nhiễu (distractor) để bài toán truy xuất không quá dễ với chỉ 3 file mẫu
    private static readonly (string Key, string Title, string Content)[] Distractors =
    {
        ("reset-pass", "Đặt lại mật khẩu tài khoản Windows/AD",
            "# Đặt lại mật khẩu tài khoản Windows/AD\n\n## 1. Tự đặt lại\nTruy cập cổng https://reset.deskpilot.local, nhập tên người dùng và mã OTP gửi về điện thoại.\n\n## 2. Quy định mật khẩu\nMật khẩu tối thiểu 12 ký tự, gồm chữ hoa, chữ thường, số và ký tự đặc biệt. Đổi định kỳ 90 ngày."),
        ("share-drive", "Truy cập ổ đĩa chung phòng ban",
            "# Truy cập ổ đĩa chung phòng ban\n\n## 1. Ánh xạ ổ đĩa\nMở File Explorer, chọn Map network drive, nhập \\\\FILE-SRV\\PhongBan và chọn ký tự ổ Z:.\n\n## 2. Lỗi không có quyền\nNếu báo Access Denied, gửi Ticket kèm tên thư mục cần quyền để trưởng phòng phê duyệt."),
        ("teams-outlook", "Cài đặt Microsoft Teams và Outlook",
            "# Cài đặt Microsoft Teams và Outlook\n\n## 1. Cài đặt\nTải bộ cài Office 365 từ Company Portal, đăng nhập bằng email công ty.\n\n## 2. Outlook không đồng bộ thư\nĐóng Outlook, xóa hồ sơ trong Control Panel > Mail rồi tạo lại hồ sơ mới."),
    };

    private static string? TryFindSamplesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "knowledge");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }

    private static string LoadSampleOrFallback(string? samplesDir, string fileName, string fallbackMarkdown)
    {
        if (!string.IsNullOrEmpty(samplesDir))
        {
            var path = Path.Combine(samplesDir, fileName);
            if (File.Exists(path)) return File.ReadAllText(path, Encoding.UTF8);
        }
        return fallbackMarkdown;
    }

    private const string FallbackVpnSop = """
        # Hướng dẫn cài đặt và kết nối VPN công ty (FortiClient VPN)

        ## 1. Thông số kết nối VPN chính thức
        - **Phần mềm bắt buộc:** FortiClient VPN (phiên bản 7.2 trở lên)
        - **Giao thức:** SSL-VPN
        - **Địa chỉ cổng (Remote Gateway):** `vpn.deskpilot.local`
        - **Cổng (Port):** `10443`
        - **Tài khoản đăng nhập:** Dùng tài khoản email công ty (ví dụ: `an.nguyen`) + mật khẩu Windows/AD.
        - **Xác thực 2 bước (MFA):** Nhập mã 6 số từ ứng dụng **Microsoft Authenticator**.

        ## 2. Khắc phục các lỗi VPN thường gặp
        - **Lỗi đứng ở 98% không kết nối được:** Chạy lệnh **Flush DNS** hoặc **Reset kết nối mạng** trong DeskPilot Client rồi thử kết nối lại.
        - **Lỗi "Permission Denied" hoặc sai mật khẩu 3 lần:** Tài khoản AD bị tạm khóa 15 phút, liên hệ IT Support qua Chat để mở khóa.
        - **Đã kết nối VPN nhưng không vào được phần mềm kế toán / ổ đĩa chung:** Tắt các phần mềm VPN cá nhân khác (1.1.1.1 WARP, NordVPN).
        """;

    private const string FallbackPrinterSop = """
        # Hướng dẫn kết nối và xử lý sự cố máy in tầng 3 (HP LaserJet Pro M404dn)

        ## 1. Thông tin máy in nội bộ tầng 3
        - **Tên máy in:** HP LaserJet Pro M404dn (Khu vực Kế toán & Hành chính — Tầng 3)
        - **Địa chỉ IP cố định:** `192.168.10.55`
        - **Đường dẫn mạng nội bộ (Shared Printer):** `\\PRINT-SRV\HP-Tang3-KeToan`

        ## 2. Cách kết nối máy in trên Windows 10 / Windows 11
        1. Nhấn `Win + R`, nhập `\\PRINT-SRV\HP-Tang3-KeToan` rồi nhấn **Enter**.
        2. Nếu kết nối trực tiếp bằng IP: Mở **Settings → Printers & scanners → Add printer using an IP address** và nhập `192.168.10.55`.

        ## 3. Xử lý nhanh khi không in được hoặc kẹt hàng đợi in
        - **Hàng đợi in bị treo (Documents Pending):** Bấm nút **Khởi động lại Print Spooler** trong DeskPilot Client.
        - **Kẹt giấy vật lý:** Tắt nguồn máy in, mở nắp khay giấy phía trước, kéo nhẹ tờ giấy bị kẹt ra.
        - **Hết mực / đèn cam nhấp nháy:** Báo IT qua DeskPilot Ticket hoặc gọi máy lẻ **104** để thay hộp mực dự phòng `HP 76A`.
        """;

    private const string FallbackWifiSop = """
        # Quy định Wi-Fi công ty và Quy trình mượn thiết bị CNTT

        ## 1. Hệ thống mạng Wi-Fi tại văn phòng
        - **Wi-Fi nhân viên (`DeskPilot-Corp`):** Đăng nhập bằng tài khoản Windows/AD cá nhân (WPA2-Enterprise).
        - **Wi-Fi khách (`DeskPilot-Guest`):** Mật khẩu hiện tại `Welcome@2026`, chỉ truy cập Internet.
        - **Wi-Fi phòng họp lớn tầng 4 (`DeskPilot-Meeting`):** Mật khẩu `Meeting#404`.

        ## 2. Quy trình mượn thiết bị CNTT (Laptop, Máy chiếu, Cáp chuyển đổi)
        1. Mở **DeskPilot Client** hoặc cổng Web Borrow Portal, chọn thiết bị **Trong kho**.
        2. **Thời hạn mượn tối đa:** Không quá **14 ngày** cho mỗi phiếu mượn. Nếu cần gia hạn phải nhắn IT Admin trước ít nhất 1 ngày.

        ## 3. Trách nhiệm khi trả và báo hỏng thiết bị
        - Nếu thiết bị phát sinh lỗi phần cứng, rơi vỡ hoặc mất mát, báo ngay cho đội ngũ IT qua mục **Báo sự cố (Ticket)** trên DeskPilot Client.
        """;

    private static async Task<(AppDbContext Db, Dictionary<Guid, string> KeyById)> BuildCorpusAsync()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"rag_eval_{Guid.NewGuid():N}")
            .Options);

        var keyById = new Dictionary<Guid, string>();
        var samples = TryFindSamplesDir();
        var docs = new List<(string Key, string Title, string Content)>
        {
            (Vpn, "", LoadSampleOrFallback(samples, "cau-hinh-vpn-lam-viec-tu-xa.md", FallbackVpnSop)),
            (Printer, "", LoadSampleOrFallback(samples, "huong-dan-ket-noi-may-in-tang-3.md", FallbackPrinterSop)),
            (Wifi, "", LoadSampleOrFallback(samples, "quy-dinh-wifi-va-muon-thiet-bi-it.md", FallbackWifiSop)),
        };
        docs.AddRange(Distractors);

        foreach (var (key, title, content) in docs)
        {
            var resolvedTitle = string.IsNullOrEmpty(title)
                ? content.Replace("\r\n", "\n").Split('\n').First(l => l.StartsWith("# ")).Substring(2).Trim()
                : title;

            var id = Guid.NewGuid();
            keyById[id] = key;
            db.KnowledgeArticles.Add(new KnowledgeArticle
            {
                Id = id,
                Title = resolvedTitle,
                Category = "General",
                Tags = string.Empty,
                Content = content,
                IsActive = true
            });

            var pieces = TextChunker.ChunkWithHeadings(content);
            for (int i = 0; i < pieces.Count; i++)
            {
                db.KnowledgeChunks.Add(new KnowledgeChunk
                {
                    Id = Guid.NewGuid(),
                    ArticleId = id,
                    ChunkIndex = i,
                    Content = pieces[i]
                });
            }
        }

        await db.SaveChangesAsync();
        return (db, keyById);
    }

    [Fact]
    public async Task RagEval_KeywordRetrieval_MeetsQualityBaseline()
    {
        var (db, keyById) = await BuildCorpusAsync();
        using var _ = db;
        var index = new KnowledgeSearchIndex();

        int inScope = 0, hitAt1 = 0, hitAt3 = 0, outScope = 0, correctReject = 0;
        double reciprocalSum = 0;
        var failures = new List<string>();

        foreach (var (query, expected) in EvalSet)
        {
            var stats = await index.SearchAsync(db, query, queryVector: null, topK: 3, minScore: 0.20);
            var relevant = stats.Hits.Where(RagRelevance.IsRelevantHit).ToList();
            var keys = relevant.Select(h => keyById[h.ArticleId]).ToList();
            var top = stats.Hits.FirstOrDefault();
            string topInfo = top == null ? "∅" : $"{keyById[top.ArticleId]}@{top.Score:0.000}";

            if (expected == None)
            {
                outScope++;
                if (relevant.Count == 0) correctReject++;
                else failures.Add($"[FALSE-ACCEPT] '{query}' → {topInfo}");
                continue;
            }

            inScope++;
            int rank = keys.IndexOf(expected);
            if (rank == 0) hitAt1++;
            if (rank >= 0 && rank < 3)
            {
                hitAt3++;
                reciprocalSum += 1.0 / (rank + 1);
            }
            if (rank != 0)
            {
                failures.Add($"[MISS rank={rank}] '{query}' (kỳ vọng {expected}) → top {topInfo}");
            }
        }

        double recall1 = (double)hitAt1 / inScope;
        double recall3 = (double)hitAt3 / inScope;
        double mrr = reciprocalSum / inScope;
        double rejectRate = (double)correctReject / outScope;

        _output.WriteLine($"Recall@1={recall1:P1}  Recall@3={recall3:P1}  MRR={mrr:0.000}  CorrectReject={rejectRate:P1}");
        foreach (var f in failures) _output.WriteLine(f);

        // Ngưỡng tối thiểu (baseline) — chỉ được nâng lên, không được hạ xuống
        Assert.True(recall3 >= EvalThresholds.MinRecallAt3, $"Recall@3 {recall3:P1} < {EvalThresholds.MinRecallAt3:P0}\n{string.Join("\n", failures)}");
        Assert.True(mrr >= EvalThresholds.MinMrr, $"MRR {mrr:0.000} < {EvalThresholds.MinMrr}\n{string.Join("\n", failures)}");
        Assert.True(rejectRate >= EvalThresholds.MinCorrectReject, $"CorrectReject {rejectRate:P1} < {EvalThresholds.MinCorrectReject:P0}\n{string.Join("\n", failures)}");
    }

    private static class EvalThresholds
    {
        // Sau khi chuẩn hóa thuật ngữ IT (wi-fi/wifi) + từ đồng nghĩa viết tắt (pass/mk/win11):
        // đạt 100% trên tập 25 câu (20 câu trong phạm vi + 5 câu ngoài phạm vi). Khóa ngưỡng >= 0.95.
        public const double MinRecallAt3 = 0.95;
        public const double MinMrr = 0.95;
        public const double MinCorrectReject = 1.0;
    }
}
