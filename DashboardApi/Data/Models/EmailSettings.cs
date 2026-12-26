using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class EmailSettings
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }

        // "IMAP" | "POP3"
        public string Protocol { get; set; } = "IMAP";
        public string Host { get; set; } = "";
        public int Port { get; set; } = 993;

        // "None" | "SslOnConnect" | "StartTls"
        public string SecurityMode { get; set; } = "SslOnConnect";
        public bool AllowSelfSigned { get; set; } = false;
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        public string Mailbox { get; set; } = "INBOX";
        public int FetchLimit { get; set; } = 15;
        public int Pop3SeenRetentionDays { get; set; } = 30;
        public string? ExcludeSenderRegex { get; set; }
        public string? ExcludeSubjectRegex { get; set; }
        public string? LinkTemplate { get; set; }

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;
    }
}