using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class RedmineSettings
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        public string BaseUrl { get; set; } = string.Empty;
        public string ApiToken { get; set; } = string.Empty;
        public int PollIntervalSec { get; set; } = 60;
        public int YellowStaleHours { get; set; } = 48;
        public int TimezoneOffsetMin { get; set; } = 0; // JS getTimezoneOffset(), напр. -180 для UTC+3

        public int? CurrentRedmineUserId { get; set; }
        public string? CurrentRedmineUsername { get; set; }
        public DateTime? LastDictionarySyncUtc { get; set; }

        public bool TasksDefaultGreenOpen { get; set; } = true;
        public bool TasksDefaultYellowOpen { get; set; } = false; // Жёлтая зона по умолчанию закрыта
        public bool TasksDefaultShowParents { get; set; } = false;

        // Список зон через запятую, по умолчанию только Green
        public string HoursDefaultZones { get; set; } = "Green";
        public bool HoursDefaultShowParents { get; set; } = false;
        // false = перерасход по SpentHoursTotal, true = перерасход только если SpentHoursMe > EstimatedHours
        public bool HoursOverrunByMeOnly { get; set; } = false;

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;

        public List<RedmineSource> Sources { get; set; } = new();
        public List<RedmineStatusMap> StatusMaps { get; set; } = new();
        public List<RedmineProjectCache> Projects { get; set; } = new();
    }
}
