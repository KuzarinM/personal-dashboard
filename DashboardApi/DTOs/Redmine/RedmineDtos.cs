namespace DashboardApi.DTOs.Redmine
{
    public record RedmineSourceDto(
        int? Id,
        string Name,
        string QueryParams,
        string? ProjectIdentifier,
        bool IsEnabled,
        DateTime? LastSyncAtUtc = null,
        DateTime? LastMaxUpdatedOnUtc = null,
        string? LastError = null
    );

    public record RedmineStatusMapDto(
        int RedmineStatusId,
        string StatusName,
        bool IsClosed,
        string Zone
    );

    public record RedmineProjectDto(
        int RedmineProjectId,
        string Name,
        string Identifier
    );

    public record SaveRedmineSettingsDto(
        string BaseUrl,
        string? ApiToken,
        int PollIntervalSec,
        int YellowStaleHours,
        int TimezoneOffsetMin
    );

    public record SaveRedmineSourcesDto(
        List<RedmineSourceDto> Sources
    );

    public record SaveStatusZonesDto(
        List<RedmineStatusMapDto> Statuses
    );

    public record ActiveWorkActionDto(
        int? TzOffsetMinutes = null
    );

    public record RedmineIssueViewDto(
        int RedmineIssueId,
        string Subject,
        int ProjectId,
        string ProjectName,
        int StatusId,
        string StatusName,
        string Zone,
        int? AssignedToId,
        string? AssignedToName,
        bool IsAssignedToMe,
        int? ParentIssueId,
        bool HasChildren,
        double? EstimatedHours,
        double SpentHoursTotal,
        double SpentHoursMe,
        double? RemainingHours,
        int InternalTrackedMinutes,
        DateTime UpdatedOnUtc,
        DateTime ZoneChangedAtUtc,
        double HoursInZone,
        bool IsYellowStale,
        bool HasUnreadZoneChange,
        List<int> MatchedSourceIds
    );

    public record RedmineActiveSessionViewDto(
        int? RedmineIssueId,
        string? IssueSubject,
        DateTime? StartedAtUtc,
        int? PausedByBreakIssueId,
        string? PausedByBreakSubject
    );

    public record RedmineSettingsViewDto(
            string BaseUrl,
            bool HasToken,
            int PollIntervalSec,
            int YellowStaleHours,
            int TimezoneOffsetMin,
            int? CurrentRedmineUserId,
            string? CurrentRedmineUsername,
            DateTime? LastDictionarySyncUtc,
            List<RedmineSourceDto> Sources,
            List<RedmineStatusMapDto> Statuses,
            List<RedmineProjectDto> Projects,
            RedmineWidgetPrefsDto WidgetPrefs
        );

    public record RedmineDashboardStateDto(
        bool IsConfigured,
        string BaseUrl,
        int YellowStaleHours,
        int? CurrentRedmineUserId,
        string? CurrentRedmineUsername,
        RedmineActiveSessionViewDto? ActiveSession,
        List<RedmineIssueViewDto> Issues,
        List<RedmineStatusMapDto> Statuses,
        List<RedmineProjectDto> Projects,
        List<RedmineSourceDto> Sources,
        RedmineWidgetPrefsDto WidgetPrefs
    );

    public record RedmineWidgetPrefsDto(
        bool TasksDefaultGreenOpen,
        bool TasksDefaultYellowOpen,
        bool TasksDefaultShowParents,
        List<string> HoursDefaultZones,
        bool HoursDefaultShowParents,
        bool HoursOverrunByMeOnly
    );
}