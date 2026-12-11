using DeskPilot.Server.Security;
using DeskPilot.Server.Services.Reports;
using DeskPilot.Shared.DTO;
using DeskPilot.Shared.Security;
using Microsoft.AspNetCore.Mvc;

namespace DeskPilot.Server.Controllers
{
    [ApiController]
    [Route("api/reports")]
    [RequirePermission(Permissions.DashboardView)]
    public class ReportsController : ControllerBase
    {
        private readonly IReportService _reportService;

        public ReportsController(IReportService reportService)
        {
            _reportService = reportService;
        }

        // GET api/reports/summary?days=30
        [HttpGet("summary")]
        public async Task<ActionResult<ReportSummaryDto>> GetSummary(
            [FromQuery] int days = 30,
            CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            var summary = await _reportService.GetSummaryAsync(days, auth.OperatorName, ct);
            return Ok(summary);
        }

        // GET api/reports/export/csv?section=all&days=30
        [HttpGet("export/csv")]
        public async Task<IActionResult> ExportCsv(
            [FromQuery] string section = "all",
            [FromQuery] int days = 30,
            CancellationToken ct = default)
        {
            var (content, fileName) = await _reportService.ExportCsvAsync(section, days, ct);
            return File(content, "text/csv; charset=utf-8", fileName);
        }

        // GET api/reports/export/html?days=30
        [HttpGet("export/html")]
        public async Task<IActionResult> ExportHtml(
            [FromQuery] int days = 30,
            CancellationToken ct = default)
        {
            var auth = HttpContext.GetAuthContext();
            var (content, fileName) = await _reportService.ExportHtmlReportAsync(days, auth.OperatorName, ct);
            return File(content, "text/html; charset=utf-8", fileName);
        }
    }
}
