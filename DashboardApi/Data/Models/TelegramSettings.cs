using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class TelegramSettings
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        public string? Session { get; set; }
        public bool IsActive { get; set; }

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;

        public List<TelegramChatAlias> Aliases { get; set; } = new();
    }
}