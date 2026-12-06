namespace DashboardApi.DTOs.Integrations
{
    public class TelegramConfigData
    {
        public string? Session { get; set; }
        public bool Active { get; set; }
        public List<TelegramChatAliasDto> Aliases { get; set; } = new();
    }

    public class TelegramChatAliasDto
    {
        public string OriginalName { get; set; } = string.Empty;
        public string AliasName { get; set; } = string.Empty;
        public bool HideText { get; set; } = false;
    }

    public class TelegramSettingsDto
    {
        public bool IsConfigured { get; set; }
        public List<TelegramChatAliasDto> Aliases { get; set; } = new();
        public List<string> RecentChats { get; set; } = new();
    }

    public class UpdateTelegramSettingsDto
    {
        public List<TelegramChatAliasDto> Aliases { get; set; } = new();
    }
}