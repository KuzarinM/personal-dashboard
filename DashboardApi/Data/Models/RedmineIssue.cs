using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class RedmineIssue
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        public int RedmineIssueId { get; set; }

        public string Subject { get; set; } = string.Empty;
        public int ProjectId { get; set; }
        public string ProjectName { get; set; } = string.Empty;
        public int StatusId { get; set; }
        public string StatusName { get; set; } = string.Empty;
        // "Green" | "Yellow" | "Gray"
        public string Zone { get; set; } = "Gray";

        public int? AssignedToId { get; set; }
        public string? AssignedToName { get; set; }
        public int? ParentIssueId { get; set; }
        public bool HasChildren { get; set; }

        public double? EstimatedHours { get; set; }
        public double SpentHoursTotal { get; set; }
        public double SpentHoursMe { get; set; }

        public DateTime UpdatedOnUtc { get; set; }
        public DateTime ZoneChangedAtUtc { get; set; }
        public bool HasUnreadZoneChange { get; set; }
        public DateTime FirstSeenAtUtc { get; set; }
        public DateTime LastSyncedAtUtc { get; set; }

        // Какие источники сейчас видят эту задачу (JSON массив ID источников)
        public string MatchedSourceIdsJson { get; set; } = "[]";
        public bool IsInActiveSource { get; set; } = true;

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;
    }
}