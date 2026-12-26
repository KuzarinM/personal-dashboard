using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class TelegramChatAlias
    {
        public int Id { get; set; }
        public int TelegramSettingsId { get; set; }
        public string OriginalName { get; set; } = "";
        public string AliasName { get; set; } = "";
        public bool HideText { get; set; } = false;

        [JsonIgnore]
        public TelegramSettings TelegramSettings { get; set; } = null!;
    }
}