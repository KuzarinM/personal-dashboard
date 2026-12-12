using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DashboardApi.Controllers
{
    [Route("api/admin")]
    [ApiController]
    [Authorize]
    public class AdminController : ControllerBase
    {
        private const string AuthentikProvider = "Authentik";
        private readonly AppDbContext _db;
        private readonly AuthService _auth;
        private readonly ILogger<AdminController> _logger;

        public AdminController(AppDbContext db, AuthService auth, ILogger<AdminController> logger)
        {
            _db = db;
            _auth = auth;
            _logger = logger;
        }

        private bool IsAdmin()
        {
            var claim = User.FindFirst("isAdmin");
            return claim != null && claim.Value.ToLower() == "true";
        }

        // --- 1. USER MANAGEMENT ---

        [HttpGet("users")]
        public async Task<IActionResult> GetUsers()
        {
            if (!IsAdmin()) return Forbid();

            var users = await _db.Users
                .AsNoTracking()
                .Select(u => new
                {
                    u.Id,
                    u.Username,
                    u.Email,
                    u.IsAdmin,
                    u.StatusText,
                    u.LastStatusUpdate,
                    DashboardsCount = u.Dashboards.Count,
                    AuthentikSub = u.ExternalLogins
                        .Where(l => l.LoginProvider == AuthentikProvider)
                        .Select(l => l.ProviderKey)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return Ok(users);
        }

        public record AdminLinkAuthentikDto(string ProviderKey, bool ForceTransfer = false);

        [HttpPost("users/{id}/authentik-link")]
        public async Task<IActionResult> LinkAuthentik(int id, [FromBody] AdminLinkAuthentikDto dto)
        {
            if (!IsAdmin()) return Forbid();
            if (string.IsNullOrWhiteSpace(dto.ProviderKey))
                return BadRequest(new { error = "ProviderKey (sub) is required" });

            var sub = dto.ProviderKey.Trim();
            var targetUser = await _db.Users.FirstOrDefaultAsync(u => u.Id == id);
            if (targetUser == null) return NotFound(new { error = "User not found" });

            var existingBySub = await _db.UserExternalLogins
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.LoginProvider == AuthentikProvider && x.ProviderKey == sub);

            if (existingBySub != null && existingBySub.UserId != id)
            {
                if (!dto.ForceTransfer)
                {
                    return Conflict(new
                    {
                        error = $"sub уже привязан к пользователю '{existingBySub.User.Username}' (ID: {existingBySub.UserId}).",
                        conflictUserId = existingBySub.UserId,
                        conflictUsername = existingBySub.User.Username
                    });
                }

                // Переносим sub от старого/случайно созданного аккаунта
                _db.UserExternalLogins.Remove(existingBySub);
                await _db.SaveChangesAsync();
            }

            var existingForTarget = await _db.UserExternalLogins
                .FirstOrDefaultAsync(x => x.UserId == id && x.LoginProvider == AuthentikProvider);

            if (existingForTarget != null)
            {
                existingForTarget.ProviderKey = sub;
            }
            else
            {
                _db.UserExternalLogins.Add(new UserExternalLogin
                {
                    UserId = id,
                    LoginProvider = AuthentikProvider,
                    ProviderKey = sub,
                    CreatedAtUtc = DateTime.UtcNow
                });
            }

            await _db.SaveChangesAsync();
            return Ok(new { success = true, authentikSub = sub });
        }

        [HttpDelete("users/{id}/authentik-link")]
        public async Task<IActionResult> UnlinkAuthentik(int id)
        {
            if (!IsAdmin()) return Forbid();

            var link = await _db.UserExternalLogins
                .FirstOrDefaultAsync(x => x.UserId == id && x.LoginProvider == AuthentikProvider);

            if (link != null)
            {
                _db.UserExternalLogins.Remove(link);
                await _db.SaveChangesAsync();
            }

            return Ok(new { success = true });
        }

        [HttpPost("users/{id}/reset-password")]
        public async Task<IActionResult> ResetPassword(int id)
        {
            if (!IsAdmin()) return Forbid();

            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();

            var newPass = Guid.NewGuid().ToString("n").Substring(0, 8);
            user.PasswordHash = _auth.HashPassword(newPass);
            await _db.SaveChangesAsync();

            _logger.LogWarning($"[ADMIN] Password reset for user '{user.Username}'. NEW PASS: {newPass}");
            return Ok(new { success = true, newPassword = newPass });
        }

        [HttpDelete("users/{id}")]
        public async Task<IActionResult> DeleteUser(int id)
        {
            if (!IsAdmin()) return Forbid();

            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();

            var myId = int.Parse(User.FindFirst("id")?.Value ?? "0");
            if (user.Id == myId) return BadRequest("Cannot delete yourself");

            _db.Users.Remove(user);
            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }

        // --- 2. SQL CONSOLE ---
        public record SqlDto(string Query);

        [HttpPost("sql")]
        public async Task<IActionResult> ExecuteSql([FromBody] SqlDto dto)
        {
            if (!IsAdmin()) return Forbid();
            if (string.IsNullOrWhiteSpace(dto.Query)) return BadRequest();

            var connection = _db.Database.GetDbConnection();
            try
            {
                await connection.OpenAsync();
                using var command = connection.CreateCommand();
                command.CommandText = dto.Query;

                if (dto.Query.Trim().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) ||
                    dto.Query.Trim().StartsWith("PRAGMA", StringComparison.OrdinalIgnoreCase))
                {
                    using var reader = await command.ExecuteReaderAsync();
                    var result = new List<Dictionary<string, object>>();
                    while (await reader.ReadAsync())
                    {
                        var row = new Dictionary<string, object>();
                        for (int i = 0; i < reader.FieldCount; i++)
                        {
                            row[reader.GetName(i)] = reader.GetValue(i);
                        }
                        result.Add(row);
                    }
                    return Ok(result);
                }
                else
                {
                    var rowsAffected = await command.ExecuteNonQueryAsync();
                    return Ok(new { message = $"Executed. Rows affected: {rowsAffected}" });
                }
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            finally
            {
                await connection.CloseAsync();
            }
        }

        // --- 3. SCHEMA REFLECTION ---
        [HttpGet("schema")]
        public async Task<IActionResult> GetSchema()
        {
            if (!IsAdmin()) return Forbid();

            var schema = new Dictionary<string, List<string>>();
            var connection = _db.Database.GetDbConnection();
            try
            {
                await connection.OpenAsync();
                var tables = new List<string>();
                using (var cmd = connection.CreateCommand())
                {
                    cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%';";
                    using var reader = await cmd.ExecuteReaderAsync();
                    while (await reader.ReadAsync())
                    {
                        tables.Add(reader.GetString(0));
                    }
                }

                foreach (var table in tables)
                {
                    var columns = new List<string>();
                    using (var cmd = connection.CreateCommand())
                    {
                        cmd.CommandText = $"PRAGMA table_info(\"{table}\")";
                        using var reader = await cmd.ExecuteReaderAsync();
                        while (await reader.ReadAsync())
                        {
                            columns.Add(reader["name"].ToString()!);
                        }
                    }
                    schema.Add(table, columns);
                }
                return Ok(schema);
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
            finally
            {
                await connection.CloseAsync();
            }
        }
    }
}