using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class RedmineProjectCache
    {
        public int Id { get; set; }
        public int RedmineSettingsId { get; set; }
        public int RedmineProjectId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Identifier { get; set; } = string.Empty;

        [JsonIgnore]
        public RedmineSettings RedmineSettings { get; set; } = null!;
    }
}