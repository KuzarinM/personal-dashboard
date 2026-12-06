
using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Nodes;
using DashboardApi.Hubs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace DashboardApi.Controllers
{
    [Route("api/notes")]
    [ApiController]
    [Authorize]
    public class NotesController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IHubContext<NotificationHub> _hub;

        public NotesController(AppDbContext db, IHubContext<NotificationHub> hub)
        {
            _db = db;
            _hub = hub;
        }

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

            var access = await _db.DashboardAccesses
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.DashboardId == dashboardId && a.UserId == uid);

            return access != null && access.Role == "Editor";
        }

        public record CreateNoteDto(int DashboardId, string Title, string Type);
        public record UpdateNoteDto(string? Title, string? Content, bool? IsPinned, bool? IsArchived, string? Type, int? Order);
        public record ReorderNotesDto(int DashboardId, List<int> NoteIds);

        [HttpGet("archive/{dashboardId}")]
        public async Task<IActionResult> GetArchived(int dashboardId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();

            var notes = await _db.Notes
                .AsNoTracking()
                .Where(n => n.DashboardId == dashboardId && n.IsArchived)
                .OrderByDescending(n => n.Id)
                .Select(n => new NoteDto(n.Id, n.Title, n.Content, n.IsArchived, n.IsPinned, n.Type, n.PublicId, n.Order))
                .ToListAsync();

            return Ok(notes);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateNoteDto dto)
        {
            if (!await CanEdit(dto.DashboardId)) return Forbid();

            // Новая заметка ставится в начало незакреплённых (слева) — как и раньше
            var minOrder = await _db.Notes
                .Where(n => n.DashboardId == dto.DashboardId && !n.IsArchived && !n.IsPinned)
                .Select(n => (int?)n.Order)
                .MinAsync() ?? 0;

            var note = new Note
            {
                DashboardId = dto.DashboardId,
                Title = dto.Title,
                Type = dto.Type ?? "Text",
                Content = "",
                IsPinned = false,
                IsArchived = false,
                Order = minOrder - 1
            };

            _db.Notes.Add(note);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group(dto.DashboardId.ToString()).SendAsync("InvalidateData", "notes");
            return Ok(new NoteDto(note.Id, note.Title, note.Content, note.IsArchived, note.IsPinned, note.Type, null, note.Order));
        }

        [HttpPut("reorder")]
        public async Task<IActionResult> Reorder([FromBody] ReorderNotesDto dto)
        {
            if (!await CanEdit(dto.DashboardId)) return Forbid();
            if (dto.NoteIds == null || !dto.NoteIds.Any()) return Ok(new { success = true });

            var notes = await _db.Notes
                .Where(n => n.DashboardId == dto.DashboardId && !n.IsArchived)
                .ToListAsync();

            for (int i = 0; i < dto.NoteIds.Count; i++)
            {
                var note = notes.FirstOrDefault(n => n.Id == dto.NoteIds[i]);
                if (note != null) note.Order = i;
            }

            await _db.SaveChangesAsync();
            await _hub.Clients.Group(dto.DashboardId.ToString()).SendAsync("InvalidateData", "notes");

            return Ok(new { success = true });
        }

        [HttpPatch("{id}")]
        public async Task<IActionResult> Update(int id, [FromBody] UpdateNoteDto dto)
        {
            var note = await _db.Notes.FindAsync(id);
            if (note == null) return NotFound();
            if (!await CanEdit(note.DashboardId)) return Forbid();

            if (dto.Title != null) note.Title = dto.Title;
            if (dto.Content != null) note.Content = dto.Content;
            if (dto.IsPinned.HasValue) note.IsPinned = dto.IsPinned.Value;
            if (dto.IsArchived.HasValue) note.IsArchived = dto.IsArchived.Value;
            if (dto.Type != null) note.Type = dto.Type;
            if (dto.Order.HasValue) note.Order = dto.Order.Value;

            await _db.SaveChangesAsync();
            await _hub.Clients.Group(note.DashboardId.ToString()).SendAsync("InvalidateData", "notes");
            return Ok(new { success = true });
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(int id)
        {
            var note = await _db.Notes.FindAsync(id);
            if (note == null) return NotFound();
            if (!await CanEdit(note.DashboardId)) return Forbid();

            _db.Notes.Remove(note);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group(note.DashboardId.ToString()).SendAsync("InvalidateData", "notes");
            return Ok(new { success = true });
        }
    }
}