using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class RedmineSource
    {
        public int Id { get; set; }
        public int RedmineSettingsId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string QueryParams { get; set; } = "assigned_to_id=me&status_id=open";
        public string? ProjectIdentifier { get; set; }
        public bool IsEnabled { get; set; } = true;

        public DateTime? LastMaxUpdatedOnUtc { get; set; }
        public DateTime? LastFullReconcileUtc { get; set; }
        public DateTime? LastSyncAtUtc { get; set; }
        public string? LastError { get; set; }

        [JsonIgnore]
        public RedmineSettings RedmineSettings { get; set; } = null!;
    }
}
