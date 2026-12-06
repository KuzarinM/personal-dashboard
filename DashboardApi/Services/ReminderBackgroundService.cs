
using DashboardApi.Data;
using DashboardApi.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace DashboardApi.Services
{
    public class ReminderBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _services;
        private readonly IHubContext<NotificationHub> _hub;
        private readonly ConcurrentDictionary<int, DateTime> _sentTracker = new();

        public ReminderBackgroundService(IServiceProvider services, IHubContext<NotificationHub> hub)
        {
            _services = services;
            _hub = hub;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var now = DateTime.UtcNow;

                    var reminders = await db.Reminders
                        .AsNoTracking()
                        .Where(r => r.TargetTime <= now && r.TargetTime > now.AddSeconds(-30))
                        .ToListAsync(stoppingToken);

                    foreach (var r in reminders)
                    {
                        // Отправляем строго 1 раз для конкретного TargetTime (без тройного дубля)
                        if (_sentTracker.TryGetValue(r.Id, out var alreadySentFor) && alreadySentFor == r.TargetTime)
                            continue;

                        _sentTracker[r.Id] = r.TargetTime;

                        await _hub.Clients.Group(r.DashboardId.ToString())
                            .SendAsync("ReceiveReminder", new
                            {
                                id = r.Id,
                                message = r.Message,
                                isRecurring = r.RecurrenceType != "None"
                            }, stoppingToken);
                    }

                    // Очищаем устаревшие записи трекера
                    foreach (var kv in _sentTracker)
                    {
                        if (kv.Value < now.AddMinutes(-5))
                        {
                            _sentTracker.TryRemove(kv.Key, out _);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[BG Service Error] {ex.Message}");
                }

                await Task.Delay(10000, stoppingToken);
            }
        }
    }
}