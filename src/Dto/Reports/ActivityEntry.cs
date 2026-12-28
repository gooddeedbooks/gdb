using System;

namespace Dto.Reports
{
    public class ActivityEntry
    {
        public int EntityId { get; set; }
        public string EntityName { get; set; } = string.Empty;
        public DateTime Date { get; set; }
        public string Type { get; set; } = string.Empty;
        public string? Reference { get; set; }
        public decimal? Debit { get; set; }
        public decimal? Credit { get; set; }
        public string? Warning { get; set; }
    }
}
