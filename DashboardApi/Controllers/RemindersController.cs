
using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Reminder;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DashboardApi.Controllers
{
    [Route("api/reminders")]
    [ApiController]
    [Authorize]
    public class RemindersController : ControllerBase
    {
        private readonly AppDbContext _db;

        public RemindersController(AppDbContext db) => _db = db;

        private int GetUserId()
        {
            var claim = User.FindFirst("id");
            return claim != null && int.TryParse(claim.Value, out var id) ? id : 0;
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

        [HttpGet("{dashboardId}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetList(int dashboardId)
        {
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return NotFound();

            var uid = GetUserId();
            if (!dash.IsPublic && dash.UserId != uid)
            {
                if (uid == 0) return Unauthorized();
                var hasAccess = await _db.DashboardAccesses.AnyAsync(a => a.DashboardId == dashboardId && a.UserId == uid);
                if (!hasAccess) return Forbid();
            }

            var list = await _db.Reminders
                .Where(r => r.DashboardId == dashboardId)
                .OrderBy(r => r.TargetTime)
                .Select(r => new ReminderDto(r.Id, r.Message, r.TargetTime, r.RecurrenceType, r.RecurrenceIntervalMin))
                .ToListAsync();

            return Ok(list);
        }

        [HttpPost("{dashboardId}")]
        public async Task<IActionResult> Create(int dashboardId, [FromBody] CreateReminderDto dto)
        {
            if (!await CanEdit(dashboardId)) return Forbid();

            var rem = new Reminder
            {
                DashboardId = dashboardId,
                Message = dto.Message,
                TargetTime = dto.TargetTime.ToUniversalTime(),
                RecurrenceType = dto.RecurrenceType ?? "None",
                RecurrenceIntervalMin = dto.RecurrenceIntervalMin
            };

            _db.Reminders.Add(rem);
            await _db.SaveChangesAsync();

            return Ok(new ReminderDto(rem.Id, rem.Message, rem.TargetTime, rem.RecurrenceType, rem.RecurrenceIntervalMin));
        }

        [HttpPost("{id}/ack")]
        public async Task<IActionResult> Acknowledge(int id)
        {
            var rem = await _db.Reminders.FirstOrDefaultAsync(r => r.Id == id);
            if (rem == null) return NotFound();
            if (!await CanEdit(rem.DashboardId)) return Forbid();

            if (rem.RecurrenceType == "None")
            {
                _db.Reminders.Remove(rem);
            }
            else if (rem.RecurrenceType == "Daily")
            {
                rem.TargetTime = rem.TargetTime.AddDays(1);
            }
            else if (rem.RecurrenceType == "Interval")
            {
                rem.TargetTime = DateTime.UtcNow.AddMinutes(Math.Max(1, rem.RecurrenceIntervalMin));
            }

            await _db.SaveChangesAsync();
            return Ok(new { targetTime = rem.TargetTime });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var rem = await _db.Reminders.FirstOrDefaultAsync(r => r.Id == id);
            if (rem == null) return NotFound();
            if (!await CanEdit(rem.DashboardId)) return Forbid();

            _db.Reminders.Remove(rem);
            await _db.SaveChangesAsync();
            return Ok();
        }
    }
}