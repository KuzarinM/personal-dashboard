using DashboardApi.Data.Models;
using Ical.Net;
using Ical.Net.DataTypes;

namespace DashboardApi.Services
{
    public class CalendarAggregatorService
    {
        private readonly HttpClient _http;

        public CalendarAggregatorService(HttpClient http)
        {
            _http = http;
        }

        public async Task<List<object>> GetEventsAsync(List<CalendarSource> sources, List<ManualEvent> manuals)
        {
            var result = new List<object>();
            var nowUtc = DateTime.UtcNow.Date;

            // 1. РУЧНЫЕ СОБЫТИЯ (все будущие без ограничения)
            foreach (var m in manuals)
            {
                var dateUtc = m.Date.Kind == DateTimeKind.Utc ? m.Date : m.Date.ToUniversalTime();
                if (dateUtc < nowUtc) continue;

                result.Add(new
                {
                    name = m.Name,
                    date = dateUtc,
                    source = "Manual",
                    icon = m.Icon,
                    location = "",
                    description = ""
                });
            }

            // 2. ВНЕШНИЕ КАЛЕНДАРИ (индивидуальный горизонт DaysAhead на каждый источник; 0 = 365 дней)
            var calStart = new CalDateTime(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc));

            foreach (var src in sources)
            {
                try
                {
                    int days = src.DaysAhead <= 0 ? 365 : src.DaysAhead;
                    var srcLimitUtc = nowUtc.AddDays(days);

                    var iCalString = await _http.GetStringAsync(src.Url);
                    var calendar = Calendar.Load(iCalString);

                    foreach (var component in calendar.Events)
                    {
                        var occurrences = component.GetOccurrences(calStart);
                        foreach (var occ in occurrences)
                        {
                            DateTime eventDate = occ.Period.StartTime.AsUtc;
                            if (eventDate < nowUtc) continue;
                            if (eventDate >= srcLimitUtc) break;

                            result.Add(new
                            {
                                name = component.Summary,
                                date = eventDate,
                                source = "Auto",
                                location = component.Location ?? "",
                                description = component.Description ?? "",
                                icon = src.Icon
                            });
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Calendar Error [{src.Name}]: {ex.Message}");
                }
            }

            return result.OrderBy(x => ((dynamic)x).date).Take(200).ToList();
        }
    }
}