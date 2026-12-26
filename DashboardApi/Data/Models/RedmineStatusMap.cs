using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class RedmineStatusMap
    {
        public int Id { get; set; }
        public int RedmineSettingsId { get; set; }
        public int RedmineStatusId { get; set; }
        public string StatusName { get; set; } = string.Empty;
        public bool IsClosed { get; set; }
        // "Green" | "Yellow" | "Gray"
        public string Zone { get; set; } = "Gray";

        [JsonIgnore]
        public RedmineSettings RedmineSettings { get; set; } = null!;
    }
}