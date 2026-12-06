
using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Weather;
using DashboardApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace DashboardApi.Controllers
{
    [Route("api/weather")]
    [ApiController]
    public class WeatherController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly WeatherService _service;

        public WeatherController(AppDbContext db, WeatherService service)
        {
            _db = db;
            _service = service;
        }

        private int GetUserId()
        {
            var claim = User.FindFirst("id");
            return claim != null && int.TryParse(claim.Value, out var id) ? id : 0;
        }

        private async Task<bool> CanRead(Dashboard dash)
        {
            if (dash.IsPublic) return true;
            var uid = GetUserId();
            if (uid == 0) return false;
            if (dash.UserId == uid) return true;
            return await _db.DashboardAccesses.AnyAsync(a => a.DashboardId == dash.Id && a.UserId == uid);
        }

        [HttpGet("search")]
        public async Task<IActionResult> SearchCity([FromQuery] string q)
        {
            if (string.IsNullOrWhiteSpace(q)) return Ok(new List<object>());
            var results = await _service.SearchCityAsync(q);
            return Ok(results);
        }

        [HttpPut("dashboards/{dashboardId}/settings")]
        [Authorize]
        public async Task<IActionResult> SaveSettings(int dashboardId, [FromBody] WeatherConfigDto dto)
        {
            var dash = await _db.Dashboards
                .Include(d => d.Integrations)
                .FirstOrDefaultAsync(d => d.Id == dashboardId);

            if (dash == null) return NotFound();
            if (dash.UserId != GetUserId()) return Forbid();

            var integration = dash.Integrations.FirstOrDefault(i => i.Type == "Weather");
            if (integration == null)
            {
                integration = new Integration { DashboardId = dashboardId, Type = "Weather" };
                _db.Integrations.Add(integration);
            }

            integration.ConfigJson = JsonConvert.SerializeObject(dto);
            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }

        [HttpGet("dashboards/{dashboardId}")]
        public async Task<IActionResult> GetDashboardWeather(int dashboardId)
        {
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return NotFound();
            if (!await CanRead(dash)) return GetUserId() == 0 ? Unauthorized() : Forbid();

            var integration = await _db.Integrations
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Weather");

            if (integration == null || string.IsNullOrEmpty(integration.ConfigJson))
                return Ok(new { notConfigured = true });

            try
            {
                var config = JsonConvert.DeserializeObject<WeatherConfigDto>(integration.ConfigJson);
                if (config == null) return BadRequest("Invalid config");
                var data = await _service.GetForecastAsync(config.Latitude, config.Longitude);
                return Ok(data);
            }
            catch
            {
                return StatusCode(500, "Error fetching weather");
            }
        }

        [HttpGet("dashboards/{dashboardId}/settings")]
        public async Task<IActionResult> GetWeatherSettings(int dashboardId)
        {
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return NotFound();
            if (!await CanRead(dash)) return GetUserId() == 0 ? Unauthorized() : Forbid();

            var integration = await _db.Integrations
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Weather");

            if (integration == null || string.IsNullOrEmpty(integration.ConfigJson))
                return Ok(new { });

            return Content(integration.ConfigJson, "application/json");
        }
    }
}