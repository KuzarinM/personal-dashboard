using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class RedmineActiveSession
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        public int UserId { get; set; }

        public int? RedmineIssueId { get; set; }
        public string? IssueSubject { get; set; }
        public DateTime? StartedAtUtc { get; set; }
        public int TimezoneOffsetMin { get; set; } = 0;

        // Если остановлена уходом на обед — помним, какую задачу возобновить после STOP BREAK
        public int? PausedByBreakIssueId { get; set; }
        public string? PausedByBreakSubject { get; set; }

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;
        [JsonIgnore]
        public User User { get; set; } = null!;
    }
}