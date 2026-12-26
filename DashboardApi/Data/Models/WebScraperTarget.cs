using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class WebScraperTarget
    {
        public int Id { get; set; }
        public int WebScraperSettingsId { get; set; }
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";

        // "HTML" | "RSS"
        public string TargetType { get; set; } = "HTML";
        public bool IsEnabled { get; set; } = true;

        [JsonIgnore]
        public WebScraperSettings WebScraperSettings { get; set; } = null!;
    }
}