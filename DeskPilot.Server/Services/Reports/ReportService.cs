using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Server.Data;
using DeskPilot.Server.Models.Enums;
using DeskPilot.Shared.DTO;
using Microsoft.EntityFrameworkCore;

namespace DeskPilot.Server.Services.Reports
{
    public class ReportService : IReportService
    {
        private readonly AppDbContext _db;

        public ReportService(AppDbContext db)
        {
            _db = db;
        }

        public async Task<ReportSummaryDto> GetSummaryAsync(int days = 30, string generatedBy = "IT Admin", CancellationToken ct = default)
        {
            var cutoff = days > 0 ? DateTime.UtcNow.AddDays(-days) : DateTime.MinValue;
            var today = DateTime.UtcNow.Date;

            var tickets = await _db.Tickets.AsNoTracking()
                .Where(t => t.CreatedAt >= cutoff)
                .ToListAsync(ct);

            var resolvedWithTime = tickets
                .Where(t => t.Status == TicketStatus.Resolved && t.ResolvedAt.HasValue && t.ResolvedAt.Value >= t.CreatedAt)
                .Select(t => (t.ResolvedAt!.Value - t.CreatedAt).TotalMinutes)
                .ToList();

            var ratedTickets = tickets.Where(t => t.SatisfactionRating.HasValue).ToList();

            var devices = await _db.Devices.AsNoTracking().ToListAsync(ct);
            var borrows = await _db.DeviceBorrowRecords.AsNoTracking()
                .Where(b => b.CreatedAt >= cutoff)
                .ToListAsync(ct);

            var maint = await _db.MaintenanceSchedules.AsNoTracking().ToListAsync(ct);
            var actionLogsCount = await _db.ActionLogs.AsNoTracking()
                .CountAsync(a => a.ExecutedAt >= cutoff, ct);

            return new ReportSummaryDto
            {
                PeriodDays = days,
                GeneratedAtUtc = DateTime.UtcNow,
                GeneratedBy = generatedBy,

                TotalTickets = tickets.Count,
                OpenTickets = tickets.Count(t => t.Status != TicketStatus.Resolved),
                ResolvedTickets = tickets.Count(t => t.Status == TicketStatus.Resolved),
                AvgResolutionMinutes = resolvedWithTime.Count > 0 ? Math.Round(resolvedWithTime.Average(), 1) : null,
                RatedTicketsCount = ratedTickets.Count,
                AverageCsatRating = ratedTickets.Count > 0 ? Math.Round(ratedTickets.Average(t => t.SatisfactionRating!.Value), 2) : null,

                TotalDevices = devices.Count,
                InUseDevices = devices.Count(d => d.Status == DeviceStatus.InUse),
                InStockDevices = devices.Count(d => d.Status == DeviceStatus.InStock),
                BorrowedDevices = devices.Count(d => d.Status == DeviceStatus.Borrowed),
                MaintenanceDevices = devices.Count(d => d.Status == DeviceStatus.Maintenance),
                BrokenDevices = devices.Count(d => d.Status == DeviceStatus.Broken),

                TotalBorrows = borrows.Count,
                PendingBorrows = borrows.Count(b => b.Status == BorrowStatus.Pending),
                ActiveBorrows = borrows.Count(b => b.Status == BorrowStatus.Borrowing),
                OverdueBorrows = borrows.Count(b => b.Status == BorrowStatus.Borrowing && b.ExpectedReturnDate.HasValue && b.ExpectedReturnDate.Value.Date < today),
                ReturnedBorrows = borrows.Count(b => b.Status == BorrowStatus.Returned),

                TotalMaintenance = maint.Count,
                OverdueMaintenance = maint.Count(m => m.Status != MaintenanceStatus.Completed && m.Status != MaintenanceStatus.Cancelled && m.ScheduledDate.Date < today),
                TotalActionLogs = actionLogsCount
            };
        }

        public async Task<(byte[] Content, string FileName)> ExportCsvAsync(string section = "all", int days = 30, CancellationToken ct = default)
        {
            var normalized = (section ?? "all").Trim().ToLowerInvariant();
            var cutoff = days > 0 ? DateTime.UtcNow.AddDays(-days) : DateTime.MinValue;
            var sb = new StringBuilder();

            if (normalized is "tickets" or "all")
            {
                if (normalized == "all") sb.AppendLine("=== PHIEU SU CO (TICKETS) ===");
                sb.AppendLine("Id,MayTram,NguoiBao,MoTa,TrangThai,NguoiXuLy,ThoiGianTao,ThoiGianHoanTat,MTTR_Phut,DanhGiaCSAT,DoiTuongCSAT,GopYCSAT");
                var tickets = await _db.Tickets.AsNoTracking()
                    .Where(t => t.CreatedAt >= cutoff)
                    .OrderByDescending(t => t.CreatedAt)
                    .ToListAsync(ct);

                foreach (var t in tickets)
                {
                    var mttr = t.ResolvedAt.HasValue && t.ResolvedAt.Value >= t.CreatedAt
                        ? Math.Round((t.ResolvedAt.Value - t.CreatedAt).TotalMinutes, 1).ToString(CultureInfo.InvariantCulture)
                        : "";
                    sb.AppendLine(string.Join(",",
                        t.Id,
                        Csv(t.MachineName),
                        Csv(t.UserName),
                        Csv(t.Description),
                        Csv(t.Status.ToString()),
                        Csv(t.ResolvedByName ?? t.AssignedToName ?? ""),
                        Csv(t.CreatedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm")),
                        Csv(t.ResolvedAt?.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? ""),
                        mttr,
                        t.SatisfactionRating?.ToString(CultureInfo.InvariantCulture) ?? "",
                        Csv(t.SatisfactionTarget ?? ""),
                        Csv(t.SatisfactionComment ?? "")));
                }
                if (normalized == "all") sb.AppendLine();
            }

            if (normalized is "devices" or "all")
            {
                if (normalized == "all") sb.AppendLine("=== DANH MUC THIET BI (DEVICES) ===");
                sb.AppendLine("MaThietBi,TenThietBi,Loai,Hang,Model,Serial,PhongBan,NguoiSuDung,TrangThai,HanBaoHanh");
                var devices = await _db.Devices.AsNoTracking()
                    .OrderBy(d => d.DeviceCode)
                    .ToListAsync(ct);

                foreach (var d in devices)
                {
                    sb.AppendLine(string.Join(",",
                        Csv(d.DeviceCode),
                        Csv(d.Name),
                        Csv(d.DeviceType.ToString()),
                        Csv(d.Manufacturer ?? ""),
                        Csv(d.Model ?? ""),
                        Csv(d.SerialNumber ?? ""),
                        Csv(d.Department ?? ""),
                        Csv(d.AssignedTo ?? ""),
                        Csv(d.Status.ToString()),
                        Csv(d.WarrantyExpiry?.ToString("dd/MM/yyyy") ?? "")));
                }
                if (normalized == "all") sb.AppendLine();
            }

            if (normalized is "borrows" or "all")
            {
                if (normalized == "all") sb.AppendLine("=== LICH SU MUON TRA THIET BI (BORROWS) ===");
                sb.AppendLine("MaThietBi,TenThietBi,NguoiMuon,PhongBan,NgayMuon,HanTra,NgayTraThucTe,TrangThai,NguoiDuyet,NguoiNhanTra,MucDich");
                var borrows = await _db.DeviceBorrowRecords.AsNoTracking()
                    .Include(b => b.Device)
                    .Where(b => b.CreatedAt >= cutoff)
                    .OrderByDescending(b => b.CreatedAt)
                    .ToListAsync(ct);

                foreach (var b in borrows)
                {
                    sb.AppendLine(string.Join(",",
                        Csv(b.Device?.DeviceCode ?? ""),
                        Csv(b.Device?.Name ?? ""),
                        Csv(b.BorrowerName),
                        Csv(b.BorrowerDepartment),
                        Csv(b.BorrowDate.ToLocalTime().ToString("dd/MM/yyyy")),
                        Csv(b.ExpectedReturnDate?.ToLocalTime().ToString("dd/MM/yyyy") ?? ""),
                        Csv(b.ActualReturnDate?.ToLocalTime().ToString("dd/MM/yyyy") ?? ""),
                        Csv(b.Status.ToString()),
                        Csv(b.ApprovedBy ?? ""),
                        Csv(b.ReceivedBy ?? ""),
                        Csv(b.Purpose ?? "")));
                }
                if (normalized == "all") sb.AppendLine();
            }

            if (normalized is "logs" or "all")
            {
                if (normalized == "all") sb.AppendLine("=== NHAT KY THAO TAC (AUDIT LOGS) ===");
                sb.AppendLine("Id,ThoiGian,MayNhanLenh,LenhThucThi,NguoiThucHien");
                var logs = await _db.ActionLogs.AsNoTracking()
                    .Where(a => a.ExecutedAt >= cutoff)
                    .OrderByDescending(a => a.ExecutedAt)
                    .Take(500)
                    .ToListAsync(ct);

                foreach (var l in logs)
                {
                    sb.AppendLine(string.Join(",",
                        l.Id,
                        Csv(l.ExecutedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss")),
                        Csv(l.TargetMachine),
                        Csv(l.CommandName),
                        Csv(l.ExecutedBy)));
                }
            }

            // UTF-8 BOM để Microsoft Excel nhận chuẩn tiếng Việt có dấu
            var utf8Bom = Encoding.UTF8.GetPreamble();
            var body = Encoding.UTF8.GetBytes(sb.ToString());
            var result = new byte[utf8Bom.Length + body.Length];
            Buffer.BlockCopy(utf8Bom, 0, result, 0, utf8Bom.Length);
            Buffer.BlockCopy(body, 0, result, utf8Bom.Length, body.Length);

            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
            return (result, $"DeskPilot-Report-{normalized}-{stamp}.csv");
        }

        public async Task<(byte[] Content, string FileName)> ExportHtmlReportAsync(int days = 30, string generatedBy = "IT Admin", CancellationToken ct = default)
        {
            var summary = await GetSummaryAsync(days, generatedBy, ct);
            var cutoff = days > 0 ? DateTime.UtcNow.AddDays(-days) : DateTime.MinValue;

            var recentTickets = await _db.Tickets.AsNoTracking()
                .Where(t => t.CreatedAt >= cutoff)
                .OrderByDescending(t => t.CreatedAt)
                .Take(30)
                .ToListAsync(ct);

            var recentLogs = await _db.ActionLogs.AsNoTracking()
                .Where(a => a.ExecutedAt >= cutoff)
                .OrderByDescending(a => a.ExecutedAt)
                .Take(30)
                .ToListAsync(ct);

            var periodLabel = days > 0 ? $"{days} ngày gần nhất" : "Toàn bộ thời gian";
            var mttrText = summary.AvgResolutionMinutes.HasValue ? $"{summary.AvgResolutionMinutes:0.#} phút" : "Chưa có dữ liệu";
            var csatText = summary.AverageCsatRating.HasValue ? $"{summary.AverageCsatRating:0.0} / 5 ★" : "Chưa có";

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html lang=\"vi\"><head><meta charset=\"UTF-8\"/>");
            sb.AppendLine("<title>Báo Cáo Vận Hành IT — DeskPilot</title>");
            sb.AppendLine("<style>");
            sb.AppendLine("body{font-family:'Segoe UI',Roboto,Arial,sans-serif;color:#111;background:#f5f5f7;margin:0;padding:24px;}");
            sb.AppendLine(".page{max-width:960px;margin:0 auto;background:#fff;padding:32px;border-radius:16px;box-shadow:0 2px 12px rgba(0,0,0,.06);}");
            sb.AppendLine(".top{display:flex;justify-content:space-between;align-items:flex-start;border-bottom:2px solid #141414;padding-bottom:16px;margin-bottom:24px;}");
            sb.AppendLine("h1{margin:0;font-size:22px;} .meta{font-size:12px;color:#555;margin-top:4px;}");
            sb.AppendLine(".btn-print{background:#141414;color:#fff;border:none;padding:9px 18px;border-radius:999px;font-size:12px;font-weight:600;cursor:pointer;}");
            sb.AppendLine(".kpi-grid{display:grid;grid-template-columns:repeat(4,1fr);gap:12px;margin-bottom:24px;}");
            sb.AppendLine(".kpi{background:#f8fafc;border:1px solid #e2e8f0;border-radius:12px;padding:14px;}");
            sb.AppendLine(".kpi-label{font-size:11px;color:#64748b;text-transform:uppercase;font-weight:600;}");
            sb.AppendLine(".kpi-val{font-size:22px;font-weight:700;margin-top:4px;}");
            sb.AppendLine("h2{font-size:15px;margin:24px 0 10px;border-left:4px solid #f97316;padding-left:10px;}");
            sb.AppendLine("table{width:100%;border-collapse:collapse;font-size:12px;margin-bottom:16px;}");
            sb.AppendLine("th,td{border:1px solid #e2e8f0;padding:8px 10px;text-align:left;} th{background:#f8fafc;font-weight:600;}");
            sb.AppendLine("@media print{body{background:#fff;padding:0;}.page{box-shadow:none;padding:0;}.btn-print{display:none;}}");
            sb.AppendLine("</style></head><body><div class=\"page\">");

            sb.AppendLine("<div class=\"top\"><div>");
            sb.AppendLine("<h1>BÁO CÁO TỔNG HỢP VẬN HÀNH CNTT — DESKPILOT</h1>");
            sb.AppendLine($"<div class=\"meta\">Kỳ báo cáo: <b>{Html(periodLabel)}</b> · Người xuất: <b>{Html(generatedBy)}</b> · Ngày xuất: {DateTime.Now:dd/MM/yyyy HH:mm}</div>");
            sb.AppendLine("</div><button class=\"btn-print\" onclick=\"window.print()\">In / Lưu PDF</button></div>");

            sb.AppendLine("<div class=\"kpi-grid\">");
            sb.AppendLine($"<div class=\"kpi\"><div class=\"kpi-label\">Phiếu sự cố</div><div class=\"kpi-val\">{summary.TotalTickets}</div><div class=\"meta\">Đã đóng: {summary.ResolvedTickets} · Đang mở: {summary.OpenTickets}</div></div>");
            sb.AppendLine($"<div class=\"kpi\"><div class=\"kpi-label\">MTTR &amp; CSAT</div><div class=\"kpi-val\">{Html(mttrText)}</div><div class=\"meta\">CSAT: {Html(csatText)} ({summary.RatedTicketsCount} đánh giá)</div></div>");
            sb.AppendLine($"<div class=\"kpi\"><div class=\"kpi-label\">Tài sản thiết bị</div><div class=\"kpi-val\">{summary.TotalDevices}</div><div class=\"meta\">Sẵn sàng: {summary.InStockDevices} · Mượn: {summary.BorrowedDevices}</div></div>");
            sb.AppendLine($"<div class=\"kpi\"><div class=\"kpi-label\">Nhật ký can thiệp</div><div class=\"kpi-val\">{summary.TotalActionLogs}</div><div class=\"meta\">Phiếu mượn quá hạn: {summary.OverdueBorrows}</div></div>");
            sb.AppendLine("</div>");

            sb.AppendLine("<h2>1. Danh sách Phiếu Sự Cố gần đây</h2><table><thead><tr><th>#</th><th>Máy trạm</th><th>Người báo</th><th>Nội dung</th><th>Trạng thái</th><th>Người xử lý</th><th>Ngày tạo</th></tr></thead><tbody>");
            foreach (var t in recentTickets)
            {
                sb.AppendLine($"<tr><td>{t.Id}</td><td>{Html(t.MachineName)}</td><td>{Html(t.UserName)}</td><td>{Html(t.Description)}</td><td>{Html(t.Status.ToString())}</td><td>{Html(t.ResolvedByName ?? t.AssignedToName ?? "—")}</td><td>{t.CreatedAt.ToLocalTime():dd/MM/yyyy HH:mm}</td></tr>");
            }
            if (recentTickets.Count == 0) sb.AppendLine("<tr><td colspan=\"7\">Không có phiếu sự cố trong kỳ.</td></tr>");
            sb.AppendLine("</tbody></table>");

            sb.AppendLine("<h2>2. Nhật Ký Thao Tác (Audit Logs) gần đây</h2><table><thead><tr><th>Thời gian</th><th>Máy nhận lệnh</th><th>Lệnh / Hành động</th><th>Người thực hiện</th></tr></thead><tbody>");
            foreach (var l in recentLogs)
            {
                sb.AppendLine($"<tr><td>{l.ExecutedAt.ToLocalTime():dd/MM/yyyy HH:mm:ss}</td><td>{Html(l.TargetMachine)}</td><td>{Html(l.CommandName)}</td><td>{Html(l.ExecutedBy)}</td></tr>");
            }
            if (recentLogs.Count == 0) sb.AppendLine("<tr><td colspan=\"4\">Không có nhật ký thao tác trong kỳ.</td></tr>");
            sb.AppendLine("</tbody></table></div></body></html>");

            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
            return (Encoding.UTF8.GetBytes(sb.ToString()), $"DeskPilot-BaoCao-{stamp}.html");
        }

        private static string Csv(string? value)
        {
            var s = value ?? string.Empty;
            if (s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r'))
            {
                return $"\"{s.Replace("\"", "\"\"")}\"";
            }
            return s;
        }

        private static string Html(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
    }
}
