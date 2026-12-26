using DashboardApi.Data;
using Microsoft.EntityFrameworkCore;
using System.Collections.Concurrent;

namespace DashboardApi.Services
{
    public class RedmineBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _services;
        private readonly ILogger<RedmineBackgroundService> _logger;
        private readonly ConcurrentDictionary<int, DateTime> _lastPolled = new();

        public RedmineBackgroundService(IServiceProvider services, ILogger<RedmineBackgroundService> logger)
        {
            _services = services;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await Task.Delay(7000, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _services.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    var redmineService = scope.ServiceProvider.GetRequiredService<RedmineService>();

                    var configs = await db.RedmineSettings
                        .AsNoTracking()
                        .Where(s => s.BaseUrl != "" && s.ApiToken != "")
                        .Select(s => new { s.DashboardId, s.PollIntervalSec })
                        .ToListAsync(stoppingToken);

                    var now = DateTime.UtcNow;

                    foreach (var cfg in configs)
                    {
                        var interval = Math.Max(15, cfg.PollIntervalSec);
                        if (_lastPolled.TryGetValue(cfg.DashboardId, out var last) && (now - last).TotalSeconds < interval)
                            continue;

                        _lastPolled[cfg.DashboardId] = now;
                        try
                        {
                            await redmineService.SyncDashboardIssuesAsync(cfg.DashboardId, false, stoppingToken);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "[RedmineBG] Error polling Dash {DashboardId}", cfg.DashboardId);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[RedmineBG] Loop error");
                }

                await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }
    }
}