using System.Threading;
using System.Threading.Tasks;
using DeskPilot.Shared.DTO;

namespace DeskPilot.Server.Services.Reports
{
    public interface IReportService
    {
        Task<ReportSummaryDto> GetSummaryAsync(int days = 30, string generatedBy = "IT Admin", CancellationToken ct = default);
        Task<(byte[] Content, string FileName)> ExportCsvAsync(string section = "all", int days = 30, CancellationToken ct = default);
        Task<(byte[] Content, string FileName)> ExportHtmlReportAsync(int days = 30, string generatedBy = "IT Admin", CancellationToken ct = default);
    }
}
