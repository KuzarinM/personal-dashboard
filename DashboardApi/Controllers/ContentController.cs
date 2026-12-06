
using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Categories;
using DashboardApi.DTOs.Nodes;
using DashboardApi.Hubs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace DashboardApi.Controllers
{
    [Route("api/content")]
    [ApiController]
    [Authorize]
    public class ContentController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IHubContext<NotificationHub> _hub;

        public ContentController(AppDbContext db, IHubContext<NotificationHub> hub)
        {
            _db = db;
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

        [HttpPut("{dashboardId}/structure")]
        public async Task<IActionResult> UpdateStructure(int dashboardId, [FromBody] UpdateContentDto dto)
        {
            if (!await CanEdit(dashboardId)) return Forbid();

            var dash = await _db.Dashboards
                .Include(d => d.Categories).ThenInclude(c => c.Items)
                .FirstOrDefaultAsync(d => d.Id == dashboardId);

            if (dash == null) return NotFound();

            _db.Items.RemoveRange(dash.Categories.SelectMany(c => c.Items));
            _db.Categories.RemoveRange(dash.Categories);

            int catOrder = 0;
            foreach (var catDto in dto.Categories)
            {
                var newCat = new Category
                {
                    Title = catDto.Title,
                    Order = catOrder++,
                    DashboardId = dashboardId,
                    Items = catDto.Items.Select(i => new Item
                    {
                        Name = i.Name,
                        Url = i.Url,
                        UrlLocal = i.UrlLocal,
                        Description = i.Description,
                        Icon = i.Icon
                    }).ToList()
                };
                _db.Categories.Add(newCat);
            }

            await _db.SaveChangesAsync();
            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "content");
            return Ok(new { success = true });
        }

        [HttpGet("{dashboardId}/notes")]
        [AllowAnonymous]
        public async Task<IActionResult> GetActiveNotes(int dashboardId)
        {
            if (!await CanRead(dashboardId))
                return GetUserId() == 0 ? Unauthorized() : Forbid();

            var notes = await _db.Notes
                .AsNoTracking()
                .Where(n => n.DashboardId == dashboardId && !n.IsArchived)
                .OrderByDescending(n => n.IsPinned)
                .ThenBy(n => n.Order)
                .ThenByDescending(n => n.Id)
                .Select(n => new NoteDto(n.Id, n.Title, n.Content, n.IsArchived, n.IsPinned, n.Type, n.PublicId, n.Order))
                .ToListAsync();

            return Ok(notes);
        }

        [HttpGet("{dashboardId}/notes/archive")]
        public async Task<IActionResult> GetArchivedNotes(int dashboardId)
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

        [HttpPut("{dashboardId}/notes")]
        public async Task<IActionResult> SaveActiveNotes(int dashboardId, [FromBody] List<NoteDto> notesDto)
        {
            if (!await CanEdit(dashboardId)) return Forbid();

            var existingNotes = await _db.Notes
                .Where(n => n.DashboardId == dashboardId && !n.IsArchived)
                .ToListAsync();

            var processedNotes = new List<Note>();
            int orderIndex = 0;

            foreach (var dto in notesDto)
            {
                Note? note = null;
                if (dto.Id.HasValue && dto.Id.Value > 0)
                    note = existingNotes.FirstOrDefault(n => n.Id == dto.Id.Value);

                if (note == null)
                {
                    note = new Note { DashboardId = dashboardId, IsArchived = false };
                    _db.Notes.Add(note);
                }

                note.Title = dto.Title;
                note.Content = dto.Content;
                note.IsPinned = dto.IsPinned;
                note.PublicId = dto.PublicId;
                note.Type = dto.Type ?? "Text";
                note.Order = orderIndex++;

                processedNotes.Add(note);
            }

            var notesToDelete = existingNotes.Where(en => !processedNotes.Contains(en)).ToList();
            if (notesToDelete.Any()) _db.Notes.RemoveRange(notesToDelete);

            await _db.SaveChangesAsync();

            var result = processedNotes.Select(n => new NoteDto(n.Id, n.Title, n.Content, n.IsArchived, n.IsPinned, n.Type, n.PublicId, n.Order)).ToList();
            return Ok(result);
        }

        [HttpPost("{dashboardId}/notes/{noteId}/share")]
        public async Task<IActionResult> ShareNote(int dashboardId, int noteId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            var note = await _db.Notes.FirstOrDefaultAsync(n => n.Id == noteId && n.DashboardId == dashboardId);
            if (note == null) return NotFound();

            if (note.PublicId == null) note.PublicId = Guid.NewGuid();
            await _db.SaveChangesAsync();

            return Ok(new { publicId = note.PublicId });
        }

        [HttpDelete("{dashboardId}/notes/{noteId}/share")]
        public async Task<IActionResult> UnshareNote(int dashboardId, int noteId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            var note = await _db.Notes.FirstOrDefaultAsync(n => n.Id == noteId && n.DashboardId == dashboardId);
            if (note == null) return NotFound();

            note.PublicId = null;
            await _db.SaveChangesAsync();

            return Ok();
        }

        [HttpPost("{dashboardId}/notes/{noteId}/archive")]
        public async Task<IActionResult> ArchiveNote(int dashboardId, int noteId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            var note = await _db.Notes.FirstOrDefaultAsync(n => n.Id == noteId && n.DashboardId == dashboardId);
            if (note == null) return NotFound();

            note.IsArchived = true;
            await _db.SaveChangesAsync();

            return Ok(new { success = true });
        }

        [HttpPost("{dashboardId}/notes/{noteId}/restore")]
        public async Task<IActionResult> RestoreNote(int dashboardId, int noteId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            var note = await _db.Notes.FirstOrDefaultAsync(n => n.Id == noteId && n.DashboardId == dashboardId);
            if (note == null) return NotFound();

            note.IsArchived = false;
            await _db.SaveChangesAsync();

            return Ok(new { success = true });
        }

        [HttpDelete("{dashboardId}/notes/{noteId}")]
        public async Task<IActionResult> DeleteNote(int dashboardId, int noteId)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            var note = await _db.Notes.FirstOrDefaultAsync(n => n.Id == noteId && n.DashboardId == dashboardId);
            if (note == null) return NotFound();

            _db.Notes.Remove(note);
            await _db.SaveChangesAsync();

            return Ok(new { success = true });
        }
    }
}