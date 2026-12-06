
using DashboardApi.Data;
using DashboardApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DashboardApi.Controllers
{
    [Route("api/events")]
    [ApiController]
    public class EventsController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly CalendarAggregatorService _service;

        public EventsController(AppDbContext db, CalendarAggregatorService service)
        {
            _db = db;
            _service = service;
        }

        private int GetUserId()
        {
            var claim = User.FindFirst("id");
            return claim != null && int.TryParse(claim.Value, out var id) ? id : 0;
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetEvents(int id)
        {
            var dash = await _db.Dashboards
                .AsNoTracking()
                .Include(d => d.Calendars)
                .Include(d => d.ManualEvents)
                .FirstOrDefaultAsync(d => d.Id == id);

            if (dash == null) return NotFound();

            var uid = GetUserId();
            if (!dash.IsPublic && dash.UserId != uid)
            {
                if (uid == 0) return Unauthorized();
                var hasAccess = await _db.DashboardAccesses.AnyAsync(a => a.DashboardId == id && a.UserId == uid);
                if (!hasAccess) return Forbid();
            }

            var events = await _service.GetEventsAsync(dash.Calendars, dash.ManualEvents);
            return Ok(events);
        }
    }
}