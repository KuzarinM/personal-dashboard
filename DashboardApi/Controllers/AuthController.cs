using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace DashboardApi.Controllers
{
    [Route("api/auth")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private const string AuthentikProvider = "Authentik";
        private readonly AppDbContext _db;
        private readonly AuthService _auth;
        private readonly ILogger<AuthController> _logger;
        private readonly IMemoryCache _cache;
        private readonly IAuthenticationSchemeProvider _schemes;

        public AuthController(
            AppDbContext db,
            AuthService auth,
            ILogger<AuthController> logger,
            IMemoryCache cache,
            IAuthenticationSchemeProvider schemes)
        {
            _db = db;
            _auth = auth;
            _logger = logger;
            _cache = cache;
            _schemes = schemes;
        }

        public record LoginDto(string Username, string Password);
        public record ResetPasswordDto(string Username);
        public record SsoExchangeDto(string Code);
        public record LinkInitDto(string? ReturnUrl);

        private int GetUserId()
        {
            var claim = User.FindFirst("id");
            return claim != null && int.TryParse(claim.Value, out var id) ? id : 0;
        }

        private static string NormalizeReturnUrl(string? url, string fallback = "/")
        {
            if (string.IsNullOrWhiteSpace(url)) return fallback;
            if (url.StartsWith("/") && !url.StartsWith("//")) return url;
            return fallback;
        }

        private static string? ExtractSub(ClaimsPrincipal? principal)
        {
            if (principal == null) return null;
            return principal.FindFirst("sub")?.Value
                ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        }

        [HttpGet("providers")]
        public async Task<IActionResult> GetProviders()
        {
            var scheme = await _schemes.GetSchemeAsync(AuthentikProvider);
            return Ok(new { authentikEnabled = scheme != null });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username);
            // Защита от пустого PasswordHash для пользователей, созданных только через SSO
            if (user == null || string.IsNullOrEmpty(user.PasswordHash) || !_auth.VerifyPassword(dto.Password, user.PasswordHash))
                return Unauthorized("Invalid credentials");

            var token = _auth.GenerateToken(user);
            return Ok(new { token, user.Username, user.IsAdmin });
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] LoginDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Username) || string.IsNullOrWhiteSpace(dto.Password))
                return BadRequest(new { error = "Username and password required" });

            if (await _db.Users.AnyAsync(u => u.Username == dto.Username))
                return BadRequest(new { error = "User already exists" });

            var user = new User
            {
                Username = dto.Username,
                PasswordHash = _auth.HashPassword(dto.Password),
                IsAdmin = false,
                StatusText = "Newbie",
                StatusEmoji = "👋",
                StatusColor = "zinc",
                LastStatusUpdate = DateTime.UtcNow
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync();

            var defaultDashboard = new Dashboard
            {
                UserId = user.Id,
                Title = "MAIN_DASHBOARD",
                IsPublic = false,
                ScheduleEnabled = true,
                ScheduleStart = "10:00",
                ScheduleEnd = "19:00",
                ScheduleDays = "1,2,3,4,5",
                WidgetLayout = "",
                HeaderLayout = ""
            };

            _db.Dashboards.Add(defaultDashboard);
            await _db.SaveChangesAsync();

            return Ok(new { message = "Registration successful" });
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == dto.Username);
            if (user == null)
                return NotFound("User not found");

            var newPassword = Guid.NewGuid().ToString("n").Substring(0, 8);
            user.PasswordHash = _auth.HashPassword(newPassword);
            await _db.SaveChangesAsync();

            _logger.LogWarning($"!!! PASSWORD RESET !!! User: {user.Username} | New Password: {newPassword}");
            return Ok(new { message = "Password reset. Check server logs (console or file)." });
        }

        // ==========================================
        // OIDC (AUTHENTIK): LOGIN + AUTO-CREATE
        // ==========================================

        [HttpGet("authentik/login")]
        public async Task<IActionResult> AuthentikLogin([FromQuery] string? returnUrl = "/")
        {
            if (await _schemes.GetSchemeAsync(AuthentikProvider) == null)
                return Redirect("/login?sso_error=" + Uri.EscapeDataString("Authentik SSO is not configured on server."));

            var safeReturn = NormalizeReturnUrl(returnUrl, "/");
            var props = new AuthenticationProperties
            {
                RedirectUri = $"/api/auth/authentik/callback?returnUrl={Uri.EscapeDataString(safeReturn)}"
            };

            return Challenge(props, AuthentikProvider);
        }

        [HttpGet("authentik/callback")]
        public async Task<IActionResult> AuthentikCallback([FromQuery] string? returnUrl = "/")
        {
            var authResult = await HttpContext.AuthenticateAsync("ExternalCookie");
            await HttpContext.SignOutAsync("ExternalCookie");

            if (!authResult.Succeeded || authResult.Principal == null)
            {
                return Redirect("/login?sso_error=" + Uri.EscapeDataString("Authentik authentication failed."));
            }

            var sub = ExtractSub(authResult.Principal);
            if (string.IsNullOrWhiteSpace(sub))
            {
                return Redirect("/login?sso_error=" + Uri.EscapeDataString("Authentik did not return a 'sub' claim."));
            }

            var email = authResult.Principal.FindFirst("email")?.Value
                     ?? authResult.Principal.FindFirst(ClaimTypes.Email)?.Value;
            var preferredUsername = authResult.Principal.FindFirst("preferred_username")?.Value
                                 ?? authResult.Principal.FindFirst("name")?.Value
                                 ?? authResult.Principal.FindFirst(ClaimTypes.Name)?.Value;

            // Строгий поиск по неизменному sub (без авто-слияния по username/email)
            var extLogin = await _db.UserExternalLogins
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.LoginProvider == AuthentikProvider && x.ProviderKey == sub);

            User user;
            if (extLogin != null)
            {
                user = extLogin.User;
                // Актуализируем email, если у пользователя он ещё не был заполнен
                if (string.IsNullOrEmpty(user.Email) && !string.IsNullOrEmpty(email))
                {
                    user.Email = email;
                    await _db.SaveChangesAsync();
                }
            }
            else
            {
                // Автосоздание нового пользователя с защитой от коллизий имени
                var rawBase = !string.IsNullOrWhiteSpace(preferredUsername)
                    ? preferredUsername
                    : (!string.IsNullOrWhiteSpace(email) ? email.Split('@')[0] : "sso_user");

                var sanitized = Regex.Replace(rawBase.Trim(), @"[^a-zA-Z0-9._-]", "_");
                if (string.IsNullOrWhiteSpace(sanitized)) sanitized = "sso_user";

                var candidate = sanitized;
                int suffix = 1;
                while (await _db.Users.AnyAsync(u => u.Username.ToLower() == candidate.ToLower()))
                {
                    candidate = $"{sanitized}_{suffix++}";
                }

                user = new User
                {
                    Username = candidate,
                    Email = email,
                    PasswordHash = string.Empty,
                    IsAdmin = false,
                    StatusText = "Online",
                    StatusEmoji = "👋",
                    StatusColor = "emerald",
                    LastStatusUpdate = DateTime.UtcNow
                };

                _db.Users.Add(user);
                await _db.SaveChangesAsync();

                _db.UserExternalLogins.Add(new UserExternalLogin
                {
                    UserId = user.Id,
                    LoginProvider = AuthentikProvider,
                    ProviderKey = sub,
                    CreatedAtUtc = DateTime.UtcNow
                });

                _db.Dashboards.Add(new Dashboard
                {
                    UserId = user.Id,
                    Title = "MAIN_DASHBOARD",
                    IsPublic = false,
                    ScheduleEnabled = true,
                    ScheduleStart = "10:00",
                    ScheduleEnd = "19:00",
                    ScheduleDays = "1,2,3,4,5",
                    WidgetLayout = "",
                    HeaderLayout = ""
                });

                await _db.SaveChangesAsync();
                _logger.LogInformation($"[SSO] Auto-created user '{user.Username}' for Authentik sub '{sub}'");
            }

            // Выдаём одноразовый код на 60 секунд для безопасного обмена на JWT в SPA
            var ssoCode = Guid.NewGuid().ToString("N");
            _cache.Set($"sso_code:{ssoCode}", user.Id, TimeSpan.FromSeconds(60));

            var safeReturn = NormalizeReturnUrl(returnUrl, "/");
            return Redirect($"/login?sso_code={ssoCode}&redirect={Uri.EscapeDataString(safeReturn)}");
        }

        [HttpPost("sso-exchange")]
        public async Task<IActionResult> ExchangeSsoCode([FromBody] SsoExchangeDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Code))
                return BadRequest(new { error = "Code required" });

            var cacheKey = $"sso_code:{dto.Code}";
            if (!_cache.TryGetValue(cacheKey, out int userId))
                return Unauthorized(new { error = "SSO code expired or invalid" });

            _cache.Remove(cacheKey);

            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null)
                return Unauthorized(new { error = "User not found" });

            var token = _auth.GenerateToken(user);
            return Ok(new { token, user.Username, user.IsAdmin });
        }

        // ==========================================
        // OIDC (AUTHENTIK): ВАРИАНТ А — ПРИВЯЗКА В ПРОФИЛЕ
        // ==========================================

        [HttpGet("authentik/status")]
        [Authorize]
        public async Task<IActionResult> GetAuthentikStatus()
        {
            var userId = GetUserId();
            var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null) return Unauthorized();

            var link = await _db.UserExternalLogins.AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == userId && x.LoginProvider == AuthentikProvider);

            var enabled = await _schemes.GetSchemeAsync(AuthentikProvider) != null;

            return Ok(new
            {
                authentikEnabled = enabled,
                isLinked = link != null,
                providerKey = link?.ProviderKey,
                email = user.Email,
                hasPassword = !string.IsNullOrEmpty(user.PasswordHash)
            });
        }

        [HttpPost("authentik/link-init")]
        [Authorize]
        public async Task<IActionResult> InitAuthentikLink([FromBody] LinkInitDto? dto)
        {
            if (await _schemes.GetSchemeAsync(AuthentikProvider) == null)
                return BadRequest(new { error = "Authentik SSO is not configured on server." });

            var userId = GetUserId();
            if (userId == 0) return Unauthorized();

            var ticket = Guid.NewGuid().ToString("N");
            var safeReturn = NormalizeReturnUrl(dto?.ReturnUrl, "/");

            _cache.Set($"sso_link:{ticket}", (UserId: userId, ReturnUrl: safeReturn), TimeSpan.FromMinutes(3));

            return Ok(new { url = $"/api/auth/authentik/link-start?ticket={ticket}" });
        }

        [HttpGet("authentik/link-start")]
        public async Task<IActionResult> StartAuthentikLink([FromQuery] string ticket)
        {
            if (await _schemes.GetSchemeAsync(AuthentikProvider) == null)
                return Redirect("/?sso_error=" + Uri.EscapeDataString("Authentik SSO is not configured."));

            if (string.IsNullOrWhiteSpace(ticket) || !_cache.TryGetValue($"sso_link:{ticket}", out (int UserId, string ReturnUrl) _))
                return Redirect("/?sso_error=" + Uri.EscapeDataString("Link session expired. Please try again."));

            var props = new AuthenticationProperties
            {
                RedirectUri = "/api/auth/authentik/link-callback"
            };
            props.Items["linkTicket"] = ticket;

            return Challenge(props, AuthentikProvider);
        }

        [HttpGet("authentik/link-callback")]
        public async Task<IActionResult> AuthentikLinkCallback()
        {
            var authResult = await HttpContext.AuthenticateAsync("ExternalCookie");
            await HttpContext.SignOutAsync("ExternalCookie");

            if (!authResult.Succeeded || authResult.Principal == null || authResult.Properties == null)
            {
                return Redirect("/?sso_error=" + Uri.EscapeDataString("Authentik authentication failed."));
            }

            if (!authResult.Properties.Items.TryGetValue("linkTicket", out var ticket) || string.IsNullOrWhiteSpace(ticket))
            {
                return Redirect("/?sso_error=" + Uri.EscapeDataString("Missing link ticket."));
            }

            var cacheKey = $"sso_link:{ticket}";
            if (!_cache.TryGetValue(cacheKey, out (int UserId, string ReturnUrl) linkData))
            {
                return Redirect("/?sso_error=" + Uri.EscapeDataString("Link session expired. Please try again."));
            }
            _cache.Remove(cacheKey);

            var separator = linkData.ReturnUrl.Contains('?') ? "&" : "?";
            var sub = ExtractSub(authResult.Principal);
            if (string.IsNullOrWhiteSpace(sub))
            {
                return Redirect($"{linkData.ReturnUrl}{separator}sso_error=" + Uri.EscapeDataString("Authentik did not return a 'sub' claim."));
            }

            // Проверяем, не занят ли этот sub другим аккаунтом
            var existingBySub = await _db.UserExternalLogins
                .Include(x => x.User)
                .FirstOrDefaultAsync(x => x.LoginProvider == AuthentikProvider && x.ProviderKey == sub);

            if (existingBySub != null)
            {
                if (existingBySub.UserId == linkData.UserId)
                {
                    return Redirect($"{linkData.ReturnUrl}{separator}sso_linked=1");
                }
                return Redirect($"{linkData.ReturnUrl}{separator}sso_error=" + Uri.EscapeDataString($"Этот аккаунт Authentik (sub) уже привязан к пользователю '{existingBySub.User.Username}'."));
            }

            // Проверяем, нет ли уже другого sub у текущего пользователя
            var existingByUser = await _db.UserExternalLogins
                .FirstOrDefaultAsync(x => x.UserId == linkData.UserId && x.LoginProvider == AuthentikProvider);

            if (existingByUser != null)
            {
                return Redirect($"{linkData.ReturnUrl}{separator}sso_error=" + Uri.EscapeDataString("К вашему профилю уже привязан другой Authentik. Сначала отвяжите его."));
            }

            var user = await _db.Users.FindAsync(linkData.UserId);
            if (user == null)
            {
                return Redirect("/login?sso_error=" + Uri.EscapeDataString("User not found."));
            }

            var email = authResult.Principal.FindFirst("email")?.Value
                     ?? authResult.Principal.FindFirst(ClaimTypes.Email)?.Value;
            if (string.IsNullOrEmpty(user.Email) && !string.IsNullOrEmpty(email))
            {
                user.Email = email;
            }

            _db.UserExternalLogins.Add(new UserExternalLogin
            {
                UserId = linkData.UserId,
                LoginProvider = AuthentikProvider,
                ProviderKey = sub,
                CreatedAtUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync();
            return Redirect($"{linkData.ReturnUrl}{separator}sso_linked=1");
        }

        [HttpDelete("authentik/link")]
        [Authorize]
        public async Task<IActionResult> UnlinkAuthentik()
        {
            var userId = GetUserId();
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user == null) return Unauthorized();

            if (string.IsNullOrEmpty(user.PasswordHash))
                return BadRequest(new { error = "Нельзя отвязать Authentik, так как у аккаунта не задан пароль." });

            var link = await _db.UserExternalLogins
                .FirstOrDefaultAsync(x => x.UserId == userId && x.LoginProvider == AuthentikProvider);

            if (link != null)
            {
                _db.UserExternalLogins.Remove(link);
                await _db.SaveChangesAsync();
            }

            return Ok(new { success = true });
        }
    }
}