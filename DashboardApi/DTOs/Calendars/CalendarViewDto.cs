namespace DashboardApi.DTOs.Calendars
{
    public record CalendarViewDto(
        string Url,
        string Name,
        string Icon,
        int DaysAhead = 2
    );
}
