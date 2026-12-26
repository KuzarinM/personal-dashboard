namespace DashboardApi.DTOs.Email
{
    public record EmailConfigDto(
        string Host = "",
        int Port = 993,
        bool UseSsl = true,
        string Username = "",
        string Password = "",
        string Protocol = "IMAP",
        string Mailbox = "INBOX",
        bool AllowSelfSigned = false,
        string? ExcludeSenderRegex = null,
        string? ExcludeSubjectRegex = null,
        string? LinkTemplate = null,
        int Pop3FetchLimit = 15,
        int Pop3SeenRetentionDays = 30,
        bool UseStartTls = false
    );

    public record EmailSettingsViewDto(
        string Host,
        int Port,
        bool UseSsl,
        string Username,
        bool HasPassword,
        string Protocol,
        string Mailbox,
        bool AllowSelfSigned,
        string? ExcludeSenderRegex,
        string? ExcludeSubjectRegex,
        string? LinkTemplate,
        int Pop3FetchLimit,
        int Pop3SeenRetentionDays,
        bool UseStartTls = false
    );

    public record MarkEmailSeenDto(string Uid);
}