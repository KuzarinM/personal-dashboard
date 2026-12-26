using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class WebScraperSettings
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        public string InterestsPrompt { get; set; } = "";

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;

        public List<WebScraperTarget> Targets { get; set; } = new();
    }
}