using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Redmine;
using DashboardApi.Hubs;
using DashboardApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace DashboardApi.Controllers
{
    [Route("api/redmine")]
    [ApiController]
    [Authorize]
    public class RedmineController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly RedmineService _redmine;
        private readonly IHubContext<NotificationHub> _hub;

        public RedmineController(AppDbContext db, RedmineService redmine, IHubContext<NotificationHub> hub)
        {
            _db = db;
            _redmine = redmine;
            _hub = hub;
        }

        private int GetUserId()
        {
            var claim = User.FindFirst("id");
            return claim != null && int.TryParse(claim.Value, out var id) ? id : 0;
        }

        private async Task<bool> CanRead(int dashboardId)
        {
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return false;
            if (dash.IsPublic) return true;
            var uid = GetUserId();
            if (uid == 0) return false;
            if (dash.UserId == uid) return true;
            return await _db.DashboardAccesses.AnyAsync(a => a.DashboardId == dashboardId && a.UserId == uid);
        }

        private async Task<bool> CanEdit(int dashboardId)
        {
            var uid = GetUserId();
            if (uid == 0) return false;
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return false;
            if (dash.UserId == uid) return true;
            var access = await _db.DashboardAccesses.AsNoTracking()
                .FirstOrDefaultAsync(a => a.DashboardId == dashboardId && a.UserId == uid);
            return access != null && access.Role == "Editor";
        }

        private async Task<bool> IsOwner(int dashboardId)
        {
            var uid = GetUserId();
            if (uid == 0) return false;
            return await _db.Dashboards.AsNoTracking().AnyAsync(d => d.Id == dashboardId && d.UserId == uid);
        }

        // --- 1. ОБЩИЕ НАСТРОЙКИ ДАШБОРДА ---
        [HttpGet("{dashboardId}/settings")]
        public async Task<IActionResult> GetSettings(int dashboardId)
        {
            if (!await CanRead(dashboardId)) return Forbid();

            var settings = await _db.RedmineSettings
                .AsNoTracking()
                .Include(s => s.Sources)
                .Include(s => s.StatusMaps)
                .Include(s => s.Projects)
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId);

            if (settings == null)
            {
                return Ok(new RedmineSettingsViewDto(
                    BaseUrl: "",
                    HasToken: false,
                    PollIntervalSec: 60,
                    YellowStaleHours: 48,
                    TimezoneOffsetMin: 0,
                    CurrentRedmineUserId: null,
                    CurrentRedmineUsername: null,
                    LastDictionarySyncUtc: null,
                    WidgetPrefs: DefaultWidgetPrefs(),
                    Sources: new List<RedmineSourceDto>(),
                    Statuses: new List<RedmineStatusMapDto>(),
                    Projects: new List<RedmineProjectDto>()
                ));
            }

            return Ok(new RedmineSettingsViewDto(
                BaseUrl: settings.BaseUrl,
                HasToken: !string.IsNullOrEmpty(settings.ApiToken),
                PollIntervalSec: settings.PollIntervalSec,
                YellowStaleHours: settings.YellowStaleHours,
                TimezoneOffsetMin: settings.TimezoneOffsetMin,
                CurrentRedmineUserId: settings.CurrentRedmineUserId,
                CurrentRedmineUsername: settings.CurrentRedmineUsername,
                LastDictionarySyncUtc: settings.LastDictionarySyncUtc,
                WidgetPrefs: MapWidgetPrefs(settings),
                Sources: settings.Sources.OrderBy(x => x.Id).Select(s => new RedmineSourceDto(
                    s.Id, s.Name, s.QueryParams, s.ProjectIdentifier, s.IsEnabled, s.LastSyncAtUtc, s.LastMaxUpdatedOnUtc, s.LastError
                )).ToList(),
                Statuses: settings.StatusMaps.OrderBy(x => x.RedmineStatusId).Select(st => new RedmineStatusMapDto(
                    st.RedmineStatusId, st.StatusName, st.IsClosed, st.Zone
                )).ToList(),
                Projects: settings.Projects.OrderBy(p => p.Name).Select(p => new RedmineProjectDto(
                    p.RedmineProjectId, p.Name, p.Identifier
                )).ToList()
            ));
        }

        [HttpPut("{dashboardId}/settings")]
        public async Task<IActionResult> SaveSettings(int dashboardId, [FromBody] SaveRedmineSettingsDto dto)
        {
            if (!await IsOwner(dashboardId)) return Forbid();

            var settings = await _db.RedmineSettings.FirstOrDefaultAsync(s => s.DashboardId == dashboardId);
            if (settings == null)
            {
                settings = new RedmineSettings { DashboardId = dashboardId };
                _db.RedmineSettings.Add(settings);
            }

            settings.BaseUrl = (dto.BaseUrl ?? "").Trim().TrimEnd('/');
            if (!string.IsNullOrWhiteSpace(dto.ApiToken))
            {
                settings.ApiToken = dto.ApiToken.Trim();
            }
            settings.PollIntervalSec = Math.Max(15, dto.PollIntervalSec);
            settings.YellowStaleHours = Math.Max(1, dto.YellowStaleHours);
            settings.TimezoneOffsetMin = dto.TimezoneOffsetMin;

            await _db.SaveChangesAsync();
            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine");
            return Ok(new { success = true });
        }

        [HttpPost("{dashboardId}/sync-dictionaries")]
        public async Task<IActionResult> SyncDictionaries(int dashboardId)
        {
            if (!await IsOwner(dashboardId)) return Forbid();
            try
            {
                var res = await _redmine.SyncDictionariesAsync(dashboardId);
                return Ok(new
                {
                    success = true,
                    userId = res.UserId,
                    username = res.Username,
                    statuses = res.StatusCount,
                    projects = res.ProjectCount
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPut("{dashboardId}/sources")]
        public async Task<IActionResult> SaveSources(int dashboardId, [FromBody] SaveRedmineSourcesDto dto)
        {
            if (!await IsOwner(dashboardId)) return Forbid();

            var settings = await _db.RedmineSettings
                .Include(s => s.Sources)
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId);

            if (settings == null)
            {
                settings = new RedmineSettings { DashboardId = dashboardId };
                _db.RedmineSettings.Add(settings);
                await _db.SaveChangesAsync();
            }

            var incomingIds = dto.Sources.Where(s => s.Id.HasValue).Select(s => s.Id!.Value).ToHashSet();
            var toRemove = settings.Sources.Where(s => !incomingIds.Contains(s.Id)).ToList();
            if (toRemove.Any()) _db.RedmineSources.RemoveRange(toRemove);

            foreach (var sDto in dto.Sources)
            {
                var existing = sDto.Id.HasValue ? settings.Sources.FirstOrDefault(x => x.Id == sDto.Id.Value) : null;
                var cleanQuery = NormalizeQueryParams(sDto.QueryParams, out var extractedProj);
                var projIdent = !string.IsNullOrWhiteSpace(sDto.ProjectIdentifier) ? sDto.ProjectIdentifier.Trim() : extractedProj;

                if (existing != null)
                {
                    bool filterChanged = existing.QueryParams != cleanQuery || existing.ProjectIdentifier != projIdent;
                    existing.Name = string.IsNullOrWhiteSpace(sDto.Name) ? "Source" : sDto.Name.Trim();
                    existing.QueryParams = cleanQuery;
                    existing.ProjectIdentifier = projIdent;
                    existing.IsEnabled = sDto.IsEnabled;
                    if (filterChanged)
                    {
                        existing.LastMaxUpdatedOnUtc = null;
                        existing.LastFullReconcileUtc = null;
                    }
                }
                else
                {
                    _db.RedmineSources.Add(new RedmineSource
                    {
                        RedmineSettingsId = settings.Id,
                        Name = string.IsNullOrWhiteSpace(sDto.Name) ? "Source" : sDto.Name.Trim(),
                        QueryParams = cleanQuery,
                        ProjectIdentifier = projIdent,
                        IsEnabled = sDto.IsEnabled
                    });
                }
            }

            await _db.SaveChangesAsync();
            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine");
            return Ok(new { success = true });
        }

        [HttpPut("{dashboardId}/status-zones")]
        public async Task<IActionResult> SaveStatusZones(int dashboardId, [FromBody] SaveStatusZonesDto dto)
        {
            if (!await CanEdit(dashboardId)) return Forbid();

            var settings = await _db.RedmineSettings
                .Include(s => s.StatusMaps)
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId);

            if (settings == null) return NotFound();

            var mapLookup = settings.StatusMaps.ToDictionary(x => x.RedmineStatusId);
            foreach (var item in dto.Statuses)
            {
                var normalizedZone = item.Zone is "Green" or "Yellow" or "Gray" ? item.Zone : "Gray";
                if (mapLookup.TryGetValue(item.RedmineStatusId, out var st))
                {
                    st.Zone = normalizedZone;
                }
            }

            // Пересчитываем зоны у кэшированных задач дашборда
            var zoneDict = settings.StatusMaps.ToDictionary(x => x.RedmineStatusId, x => x.Zone);
            var cachedIssues = await _db.RedmineIssues.Where(i => i.DashboardId == dashboardId).ToListAsync();
            var now = DateTime.UtcNow;

            foreach (var issue in cachedIssues)
            {
                if (zoneDict.TryGetValue(issue.StatusId, out var newZone) && issue.Zone != newZone)
                {
                    issue.Zone = newZone;
                    issue.ZoneChangedAtUtc = now;
                }
            }

            await _db.SaveChangesAsync();
            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine");
            return Ok(new { success = true });
        }

        // --- 2. ЧТЕНИЕ КЭША ЗАДАЧ И СЛОВАРЕЙ ---
        [HttpGet("{dashboardId}/state")]
        [AllowAnonymous]
        public async Task<IActionResult> GetDashboardState(int dashboardId)
        {
            if (!await CanRead(dashboardId))
                return GetUserId() == 0 ? Unauthorized() : Forbid();

            var settings = await _db.RedmineSettings
                .AsNoTracking()
                .Include(s => s.Sources)
                .Include(s => s.StatusMaps)
                .Include(s => s.Projects)
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId);

            if (settings == null || string.IsNullOrWhiteSpace(settings.BaseUrl))
            {
                return Ok(new RedmineDashboardStateDto(
                    IsConfigured: false,
                    BaseUrl: "",
                    YellowStaleHours: 48,
                    CurrentRedmineUserId: null,
                    CurrentRedmineUsername: null,
                    WidgetPrefs: DefaultWidgetPrefs(),
                    ActiveSession: null,
                    Issues: new(),
                    Statuses: new(),
                    Projects: new(),
                    Sources: new()
                ));
            }

            var uid = GetUserId();
            RedmineActiveSessionViewDto? activeSessionDto = null;
            var internalMinutesByIssue = new Dictionary<int, int>();

            if (uid > 0)
            {
                var session = await _db.RedmineActiveSessions.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.DashboardId == dashboardId && s.UserId == uid);

                if (session != null)
                {
                    activeSessionDto = new RedmineActiveSessionViewDto(
                        session.RedmineIssueId,
                        session.IssueSubject,
                        session.StartedAtUtc.HasValue ? DateTime.SpecifyKind(session.StartedAtUtc.Value, DateTimeKind.Utc) : null,
                        session.PausedByBreakIssueId,
                        session.PausedByBreakSubject
                    );
                }

                // Суммируем время по внутреннему трекеру (по RedmineIssueId или по #номер в имени)
                var userEntries = await _db.TimeEntries
                    .AsNoTracking()
                    .Include(e => e.TaskItem)
                    .Where(e => e.TaskItem.UserId == uid)
                    .Select(e => new { e.DurationMinutes, e.TaskItem.RedmineIssueId, e.TaskItem.Name })
                    .ToListAsync();

                foreach (var e in userEntries)
                {
                    int? issueId = e.RedmineIssueId;
                    if (!issueId.HasValue)
                    {
                        var m = Regex.Match(e.Name ?? "", @"#(\d+)\b");
                        if (m.Success && int.TryParse(m.Groups[1].Value, out var parsedId))
                            issueId = parsedId;
                    }
                    if (issueId.HasValue)
                    {
                        internalMinutesByIssue[issueId.Value] = internalMinutesByIssue.GetValueOrDefault(issueId.Value) + e.DurationMinutes;
                    }
                }
            }

            var now = DateTime.UtcNow;
            var issues = await _db.RedmineIssues
                .AsNoTracking()
                .Where(i => i.DashboardId == dashboardId && i.IsInActiveSource)
                .OrderByDescending(i => i.UpdatedOnUtc)
                .ToListAsync();

            var issueDtos = issues.Select(i =>
            {
                var hoursInZone = Math.Max(0, (now - i.ZoneChangedAtUtc).TotalHours);
                double? remaining = i.EstimatedHours.HasValue
                    ? Math.Round(i.EstimatedHours.Value - i.SpentHoursTotal, 2)
                    : null;

                return new RedmineIssueViewDto(
                    RedmineIssueId: i.RedmineIssueId,
                    Subject: i.Subject,
                    ProjectId: i.ProjectId,
                    ProjectName: i.ProjectName,
                    StatusId: i.StatusId,
                    StatusName: i.StatusName,
                    Zone: i.Zone,
                    AssignedToId: i.AssignedToId,
                    AssignedToName: i.AssignedToName,
                    IsAssignedToMe: settings.CurrentRedmineUserId.HasValue && i.AssignedToId == settings.CurrentRedmineUserId.Value,
                    ParentIssueId: i.ParentIssueId,
                    HasChildren: i.HasChildren,
                    EstimatedHours: i.EstimatedHours,
                    SpentHoursTotal: Math.Round(i.SpentHoursTotal, 2),
                    SpentHoursMe: Math.Round(i.SpentHoursMe, 2),
                    RemainingHours: remaining,
                    InternalTrackedMinutes: internalMinutesByIssue.GetValueOrDefault(i.RedmineIssueId),
                    UpdatedOnUtc: DateTime.SpecifyKind(i.UpdatedOnUtc, DateTimeKind.Utc),
                    ZoneChangedAtUtc: DateTime.SpecifyKind(i.ZoneChangedAtUtc, DateTimeKind.Utc),
                    HoursInZone: Math.Round(hoursInZone, 1),
                    IsYellowStale: i.Zone == "Yellow" && hoursInZone >= settings.YellowStaleHours,
                    HasUnreadZoneChange: i.HasUnreadZoneChange,
                    MatchedSourceIds: RedmineService.ParseSourceIdsList(i.MatchedSourceIdsJson)
                );
            }).ToList();

            return Ok(new RedmineDashboardStateDto(
                IsConfigured: true,
                BaseUrl: settings.BaseUrl,
                YellowStaleHours: settings.YellowStaleHours,
                CurrentRedmineUserId: settings.CurrentRedmineUserId,
                CurrentRedmineUsername: settings.CurrentRedmineUsername,
                ActiveSession: activeSessionDto,
                Issues: issueDtos,
                WidgetPrefs: MapWidgetPrefs(settings),
                Statuses: settings.StatusMaps.OrderBy(x => x.RedmineStatusId).Select(st => new RedmineStatusMapDto(
                    st.RedmineStatusId, st.StatusName, st.IsClosed, st.Zone
                )).ToList(),
                Projects: settings.Projects.OrderBy(p => p.Name).Select(p => new RedmineProjectDto(
                    p.RedmineProjectId, p.Name, p.Identifier
                )).ToList(),
                Sources: settings.Sources.OrderBy(x => x.Id).Select(s => new RedmineSourceDto(
                    s.Id, s.Name, s.QueryParams, s.ProjectIdentifier, s.IsEnabled, s.LastSyncAtUtc, s.LastMaxUpdatedOnUtc, s.LastError
                )).ToList()
            ));
        }

        // --- 3. СИНХРОНИЗАЦИЯ И СБРОС ПОМЕТОК ---
        [HttpPost("{dashboardId}/sync")]
        public async Task<IActionResult> ForceSync(int dashboardId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            try
            {
                await _redmine.SyncDashboardIssuesAsync(dashboardId, forceFull: true);
                return Ok(new { success = true });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPost("{dashboardId}/issues/{issueId}/ack")]
        public async Task<IActionResult> AckIssue(int dashboardId, int issueId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            var issue = await _db.RedmineIssues.FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.RedmineIssueId == issueId);
            if (issue != null && issue.HasUnreadZoneChange)
            {
                issue.HasUnreadZoneChange = false;
                await _db.SaveChangesAsync();
                await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine");
            }
            return Ok(new { success = true });
        }

        [HttpPost("{dashboardId}/issues/ack-all")]
        public async Task<IActionResult> AckAll(int dashboardId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            var list = await _db.RedmineIssues
                .Where(i => i.DashboardId == dashboardId && i.HasUnreadZoneChange)
                .ToListAsync();
            if (list.Any())
            {
                foreach (var i in list) i.HasUnreadZoneChange = false;
                await _db.SaveChangesAsync();
                await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine");
            }
            return Ok(new { success = true });
        }

        // --- 4. КОНТРОЛЬ ИСПОЛНЕНИЯ ---
        [HttpPost("{dashboardId}/active/{issueId}/start")]
        public async Task<IActionResult> StartActiveTask(int dashboardId, int issueId, [FromBody] ActiveWorkActionDto? dto)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            try
            {
                var session = await _redmine.StartTaskAsync(dashboardId, GetUserId(), issueId, dto?.TzOffsetMinutes);
                return Ok(session);
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPost("{dashboardId}/active/stop")]
        public async Task<IActionResult> StopActiveTask(int dashboardId, [FromBody] ActiveWorkActionDto? dto)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            var session = await _redmine.StopTaskAsync(dashboardId, GetUserId(), dto?.TzOffsetMinutes);
            return Ok(session);
        }


        private static RedmineWidgetPrefsDto DefaultWidgetPrefs() => new(
            TasksDefaultGreenOpen: true,
            TasksDefaultYellowOpen: false,
            TasksDefaultShowParents: false,
            HoursDefaultZones: new List<string> { "Green" },
            HoursDefaultShowParents: false,
            HoursOverrunByMeOnly: false
        );

        private static RedmineWidgetPrefsDto MapWidgetPrefs(RedmineSettings s)
        {
            var zones = (s.HoursDefaultZones ?? "Green")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(z => z is "Green" or "Yellow" or "Gray")
                .Distinct()
                .ToList();

            if (zones.Count == 0) zones.Add("Green");

            return new RedmineWidgetPrefsDto(
                TasksDefaultGreenOpen: s.TasksDefaultGreenOpen,
                TasksDefaultYellowOpen: s.TasksDefaultYellowOpen,
                TasksDefaultShowParents: s.TasksDefaultShowParents,
                HoursDefaultZones: zones,
                HoursDefaultShowParents: s.HoursDefaultShowParents,
                HoursOverrunByMeOnly: s.HoursOverrunByMeOnly
            );
        }

        [HttpPut("{dashboardId}/widget-prefs")]
        public async Task<IActionResult> SaveWidgetPrefs(int dashboardId, [FromBody] RedmineWidgetPrefsDto dto)
        {
            if (!await CanEdit(dashboardId)) return Forbid();

            var settings = await _db.RedmineSettings.FirstOrDefaultAsync(s => s.DashboardId == dashboardId);
            if (settings == null)
            {
                settings = new RedmineSettings { DashboardId = dashboardId };
                _db.RedmineSettings.Add(settings);
            }

            settings.TasksDefaultGreenOpen = dto.TasksDefaultGreenOpen;
            settings.TasksDefaultYellowOpen = dto.TasksDefaultYellowOpen;
            settings.TasksDefaultShowParents = dto.TasksDefaultShowParents;

            var validZones = (dto.HoursDefaultZones ?? new List<string>())
                .Where(z => z is "Green" or "Yellow" or "Gray")
                .Distinct()
                .ToList();
            settings.HoursDefaultZones = validZones.Count > 0 ? string.Join(",", validZones) : "Green";
            settings.HoursDefaultShowParents = dto.HoursDefaultShowParents;
            settings.HoursOverrunByMeOnly = dto.HoursOverrunByMeOnly;

            await _db.SaveChangesAsync();
            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine");
            return Ok(new { success = true, widgetPrefs = MapWidgetPrefs(settings) });
        }

        // Парсинг как query-строки, так и полного URL из браузера Redmine
        private static string NormalizeQueryParams(string? input, out string? extractedProject)
        {
            extractedProject = null;
            if (string.IsNullOrWhiteSpace(input)) return "assigned_to_id=me&status_id=open";

            var raw = input.Trim();
            if (Uri.TryCreate(raw, UriKind.Absolute, out var uri))
            {
                var match = Regex.Match(uri.AbsolutePath, @"/projects/([^/]+)/issues", RegexOptions.IgnoreCase);
                if (match.Success)
                {
                    extractedProject = Uri.UnescapeDataString(match.Groups[1].Value);
                }
                return uri.Query.TrimStart('?');
            }

            return raw.TrimStart('?');
        }
    }
}