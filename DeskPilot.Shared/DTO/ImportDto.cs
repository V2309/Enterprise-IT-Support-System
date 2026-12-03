using System.Collections.Generic;

namespace DeskPilot.Shared.DTO
{
    public class BulkImportResultDto
    {
        public int TotalCount { get; set; }
        public int ImportedCount { get; set; }
        public int SkippedCount { get; set; }
        public int FailedCount { get; set; }
        public List<string> Errors { get; set; } = new();
    }
}
