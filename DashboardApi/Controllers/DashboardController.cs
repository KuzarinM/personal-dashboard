
using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs;
using DashboardApi.DTOs.Calendars;
using DashboardApi.DTOs.Category;
using DashboardApi.DTOs.Dashboard;
using DashboardApi.DTOs.Dashboards;
using DashboardApi.DTOs.Events;
using DashboardApi.DTOs.Nodes;
using DashboardApi.DTOs.Settings;
using DashboardApi.Hubs;
using DashboardApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace DashboardApi.Controllers
{
    [Route("api/dashboards")]
    [ApiController]
    public class DashboardController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IHubContext<NotificationHub> _hub;
        private readonly RedmineService _redmine;

        public DashboardController(AppDbContext db, IHubContext<NotificationHub> hub, RedmineService redmine)
        {
            _db = db;
            _hub = hub;
            _redmine = redmine;
        }

        private int GetUserId()
        {
            var claim = User.FindFirst("id");
            return claim != null && int.TryParse(claim.Value, out var id) ? id : 0;
        }

        private async Task<bool> CanRead(Dashboard dash)
        {
            if (dash.IsPublic) return true;
            var userId = GetUserId();
            if (userId == 0) return false;
            if (dash.UserId == userId) return true;
            return await _db.DashboardAccesses.AnyAsync(a => a.DashboardId == dash.Id && a.UserId == userId);
        }

        private async Task<bool> CanEdit(Dashboard dash)
        {
            var userId = GetUserId();
            if (userId == 0) return false;
            if (dash.UserId == userId) return true;
            return await _db.DashboardAccesses.AnyAsync(a => a.DashboardId == dash.Id && a.UserId == userId && a.Role == "Editor");
        }

        [HttpGet("{id}")]
        [AllowAnonymous]
        public async Task<ActionResult<DashboardViewDto>> GetDashboardView(int id)
        {
            var d = await _db.Dashboards
                .AsNoTracking()
                .Include(d => d.Categories).ThenInclude(c => c.Items)
                .Include(d => d.Calendars)
                .Include(d => d.ManualEvents)
                .Include(d => d.Integrations)
                .Include(d => d.Notes)
                .Include(d => d.User)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (d == null) return NotFound("Dashboard not found");

            var userId = GetUserId();
            string myRole = "Viewer";

            if (userId != 0)
            {
                if (d.UserId == userId)
                {
                    myRole = "Owner";
                }
                else
                {
                    var access = await _db.DashboardAccesses
                        .AsNoTracking()
                        .FirstOrDefaultAsync(a => a.DashboardId == id && a.UserId == userId);
                    if (access != null) myRole = access.Role;
                }
            }

            if (!d.IsPublic && userId == 0) return Unauthorized("Access denied");
            if (!d.IsPublic && d.UserId != userId)
            {
                var hasAccess = await _db.DashboardAccesses.AnyAsync(a => a.DashboardId == id && a.UserId == userId);
                if (!hasAccess) return Forbid();
            }

            var ownerUsername = d.User.Username;
            var accessUsers = await _db.DashboardAccesses
                .Where(a => a.DashboardId == id)
                .Include(a => a.User)
                .Select(a => a.User.Username)
                .ToListAsync();

            var team = new List<string> { ownerUsername };
            team.AddRange(accessUsers);
            team = team.Distinct().ToList();

            var dto = new DashboardViewDto(
                Id: d.Id,
                Title: d.Title,
                IsPublic: d.IsPublic,
                Schedule: new ScheduleSettingsDto(
                    Enabled: d.ScheduleEnabled,
                    Start: d.ScheduleStart,
                    End: d.ScheduleEnd,
                    Days: string.IsNullOrEmpty(d.ScheduleDays) ? new List<int>() : d.ScheduleDays.Split(',').Select(int.Parse).ToList()
                ),
                Categories: d.Categories.OrderBy(c => c.Order).Select(c => new CategoryViewDto(
                    Title: c.Title,
                    Items: c.Items.Select(i => new ItemViewDto(
                        Name: i.Name,
                        Url: i.Url,
                        UrlLocal: i.UrlLocal,
                        Desc: i.Description,
                        Icon: i.Icon
                    )).ToList()
                )).ToList(),
                Calendars: d.Calendars.Select(cal => new CalendarViewDto(
                    Name: cal.Name,
                    Url: cal.Url,
                    Icon: cal.Icon,
                    DaysAhead: cal.DaysAhead
                )).ToList(),
                ManualEvents: d.ManualEvents.Select(e => new ManualEventViewDto(
                    Name: e.Name,
                    Date: e.Date,
                    Icon: e.Icon
                )).ToList(),
                Notes: d.Notes
                    .Where(n => !n.IsArchived)
                    .OrderByDescending(n => n.IsPinned)
                    .ThenBy(n => n.Order)
                    .ThenByDescending(n => n.Id)
                    .Select(n => new NoteDto(n.Id, n.Title, n.Content, n.IsArchived, n.IsPinned, n.Type, n.PublicId, n.Order))
                    .ToList(),
                ActiveIntegrations: d.Integrations.Select(i => i.Type).ToList(),
                Urgency: new UrgencySettingsDto(d.UrgencyCriticalMin, d.UrgencyWarningMin),
                WidgetLayout: d.WidgetLayout,
                HeaderLayout: d.HeaderLayout,
                MyRole: myRole,
                TeamMembers: team
            );

            return Ok(dto);
        }

        [HttpGet("{id}/access")]
        [Authorize]
        public async Task<IActionResult> GetTeam(int id)
        {
            var dash = await _db.Dashboards.FindAsync(id);
            if (dash == null) return NotFound();
            if (dash.UserId != GetUserId()) return Forbid();

            var members = await _db.DashboardAccesses
                .Where(a => a.DashboardId == id)
                .Include(a => a.User)
                .Select(a => new { a.UserId, a.User.Username, a.Role })
                .ToListAsync();

            return Ok(members);
        }

        [HttpDelete("{id}/access/{userId}")]
        [Authorize]
        public async Task<IActionResult> RemoveUser(int id, int userId)
        {
            var dash = await _db.Dashboards.FindAsync(id);
            if (dash == null) return NotFound();
            if (dash.UserId != GetUserId()) return Forbid();

            var access = await _db.DashboardAccesses.FirstOrDefaultAsync(a => a.DashboardId == id && a.UserId == userId);
            if (access != null)
            {
                _db.DashboardAccesses.Remove(access);
                await _db.SaveChangesAsync();
            }

            return Ok(new { success = true });
        }

        [HttpPost]
        [Authorize]
        public async Task<IActionResult> Create([FromBody] CreateDashboardDto dto)
        {
            var entity = new Dashboard
            {
                UserId = GetUserId(),
                Title = dto.Title,
                IsPublic = dto.IsPublic,
                ScheduleEnabled = true
            };

            _db.Dashboards.Add(entity);
            await _db.SaveChangesAsync();

            return CreatedAtAction(nameof(GetDashboardView), new { id = entity.Id }, new { id = entity.Id });
        }

        [HttpDelete("{id}")]
        [Authorize]
        public async Task<IActionResult> DeleteDashboard(int id)
        {
            var dash = await _db.Dashboards.FirstOrDefaultAsync(d => d.Id == id);
            if (dash == null) return NotFound();
            if (dash.UserId != GetUserId()) return Forbid();

            _db.Dashboards.Remove(dash);
            await _db.SaveChangesAsync();

            return Ok(new { success = true });
        }

        [HttpPatch("{id}")]
        [Authorize]
        public async Task<IActionResult> PatchDashboard(int id, [FromBody] PatchDashboardDto dto)
        {
            var dash = await _db.Dashboards.FindAsync(id);
            if (dash == null) return NotFound();
            if (dash.UserId != GetUserId()) return Forbid();

            if (dto.Title != null) dash.Title = dto.Title;
            if (dto.IsPublic.HasValue) dash.IsPublic = dto.IsPublic.Value;
            if (dto.ScheduleEnabled.HasValue) dash.ScheduleEnabled = dto.ScheduleEnabled.Value;
            if (dto.ScheduleStart != null) dash.ScheduleStart = dto.ScheduleStart;
            if (dto.ScheduleEnd != null) dash.ScheduleEnd = dto.ScheduleEnd;
            if (dto.ScheduleDays != null) dash.ScheduleDays = dto.ScheduleDays;
            if (dto.UrgencyCritical.HasValue) dash.UrgencyCriticalMin = dto.UrgencyCritical.Value;
            if (dto.UrgencyWarning.HasValue) dash.UrgencyWarningMin = dto.UrgencyWarning.Value;
            if (dto.WidgetLayout != null) dash.WidgetLayout = dto.WidgetLayout;
            if (dto.HeaderLayout != null) dash.HeaderLayout = dto.HeaderLayout;

            await _db.SaveChangesAsync();
            await _hub.Clients.Group(id.ToString()).SendAsync("InvalidateData", "layout");

            return Ok(new { success = true });
        }

        [HttpGet("list")]
        [Authorize]
        public async Task<IActionResult> GetMyDashboards()
        {
            var userId = GetUserId();
            var list = await _db.Dashboards
                .AsNoTracking()
                .Where(d => d.UserId == userId || _db.DashboardAccesses.Any(a => a.DashboardId == d.Id && a.UserId == userId))
                .Select(d => new { d.Id, d.Title, d.IsPublic, IsOwner = d.UserId == userId })
                .ToListAsync();

            return Ok(list);
        }

        [HttpGet("/api/whoami")]
        public IActionResult WhoAmI()
        {
            var remoteIp = HttpContext.Connection.RemoteIpAddress;
            if (remoteIp == null) return Ok(new { ip = "Unknown", isLocal = false });

            var ipAddress = remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4() : remoteIp;
            string ip = ipAddress.ToString();
            bool isLocal = IsPrivateIp(ipAddress);

            return Ok(new { ip, isLocal });
        }

        private static bool IsPrivateIp(IPAddress address)
        {
            if (IPAddress.IsLoopback(address)) return true;
            byte[] bytes = address.GetAddressBytes();
            switch (bytes[0])
            {
                case 10: return true;
                case 172: return bytes[1] >= 16 && bytes[1] <= 31;
                case 192: return bytes[1] == 168;
                default: return false;
            }
        }

        [HttpGet("/api/status/{dashboardId}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetStatus(int dashboardId)
        {
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return NotFound();
            if (!await CanRead(dash))
            {
                return GetUserId() == 0 ? Unauthorized() : Forbid();
            }

            var status = await _db.Statuses.AsNoTracking().FirstOrDefaultAsync(s => s.DashboardId == dashboardId);
            if (status == null)
            {
                return Ok(new
                {
                    isBreak = false,
                    breakStartTs = 0L,
                    totalBreakMs = 0L,
                    lastUpdateDate = DateTime.UtcNow
                });
            }

            return Ok(new
            {
                status.Id,
                status.IsBreak,
                status.BreakStartTs,
                status.TotalBreakMs,
                lastUpdate = DateTime.SpecifyKind(status.LastUpdate, DateTimeKind.Utc),
                status.DashboardId
            });
        }

        [HttpPost("/api/status/{dashboardId}")]
        [Authorize]
        public async Task<IActionResult> UpdateStatus(int dashboardId, [FromBody] UpdateStatusDto dto)
        {
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return NotFound();
            if (!await CanEdit(dash)) return Forbid();

            var status = await _db.Statuses.FirstOrDefaultAsync(s => s.DashboardId == dashboardId);
            if (status == null)
            {
                status = new DashboardStatus { DashboardId = dashboardId };
                _db.Statuses.Add(status);
            }

            bool wasBreak = status.IsBreak;
            status.IsBreak = dto.IsBreak;
            status.BreakStartTs = dto.BreakStartTs;
            status.TotalBreakMs = dto.TotalBreakMs;
            status.LastUpdate = dto.LastUpdateDate.Kind == DateTimeKind.Utc
                ? dto.LastUpdateDate
                : dto.LastUpdateDate.ToUniversalTime();

            await _db.SaveChangesAsync();

            if (wasBreak != dto.IsBreak)
            {
                await _redmine.HandleBreakTransitionAsync(dashboardId, GetUserId(), dto.IsBreak, dto.TzOffsetMinutes);
            }

            return Ok(new
            {
                status.Id,
                status.IsBreak,
                status.BreakStartTs,
                status.TotalBreakMs,
                lastUpdate = DateTime.SpecifyKind(status.LastUpdate, DateTimeKind.Utc),
                status.DashboardId
            });
        }

        [HttpPost("{id}/access")]
        [Authorize]
        public async Task<IActionResult> AddUser(int id, [FromBody] AddUserDto dto)
        {
            var dash = await _db.Dashboards.FindAsync(id);
            if (dash == null) return NotFound();
            if (dash.UserId != GetUserId()) return Forbid();

            var targetUser = await _db.Users
                .FirstOrDefaultAsync(u => u.Username.ToLower() == dto.Username.ToLower());

            if (targetUser == null) return BadRequest("User not found");
            if (targetUser.Id == GetUserId()) return BadRequest("Cannot invite owner");

            if (await _db.DashboardAccesses.AnyAsync(a => a.DashboardId == id && a.UserId == targetUser.Id))
                return BadRequest("User already has access");

            _db.DashboardAccesses.Add(new DashboardAccess
            {
                DashboardId = id,
                UserId = targetUser.Id,
                Role = dto.Role
            });

            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }
    }
}