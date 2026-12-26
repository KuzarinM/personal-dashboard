
using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Email;
using DashboardApi.DTOs.Integrations;
using DashboardApi.Hubs;
using DashboardApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;

namespace DashboardApi.Controllers
{
    [Route("api/integrations")]
    [ApiController]
    public class IntegrationsController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly TelegramService _tgService;
        private readonly EmailService _emailService;
        private readonly IHubContext<NotificationHub> _hub;

        public IntegrationsController(
            AppDbContext db,
            TelegramService tgService,
            EmailService emailService,
            IHubContext<NotificationHub> hub)
        {
            _db = db;
            _tgService = tgService;
            _emailService = emailService;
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

        // --- TELEGRAM ---
        public record TgLoginDto(string Phone, string? Code, string? Password);

        [HttpPost("{dashboardId}/telegram/login-start")]
        [Authorize]
        public async Task<IActionResult> StartLogin(int dashboardId, [FromBody] TgLoginDto dto)
        {
            var dash = await _db.Dashboards.FirstOrDefaultAsync(d => d.Id == dashboardId && d.UserId == GetUserId());
            if (dash == null) return Forbid();

            try
            {
                var status = await _tgService.StartAuthAsync(dashboardId, dto.Phone);
                return Ok(new { status });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpPost("{dashboardId}/telegram/login-complete")]
        [Authorize]
        public async Task<IActionResult> CompleteLogin(int dashboardId, [FromBody] TgLoginDto dto)
        {
            var dash = await _db.Dashboards.FirstOrDefaultAsync(d => d.Id == dashboardId && d.UserId == GetUserId());
            if (dash == null) return Forbid();

            try
            {
                if (string.IsNullOrEmpty(dto.Code)) return BadRequest("Code required");
                var status = await _tgService.CompleteAuthAsync(dashboardId, dto.Code, dto.Password);

                if (status == "SUCCESS") return Ok(new { success = true });
                return Ok(new { status, needsPassword = true });
            }
            catch (Exception ex)
            {
                return BadRequest(new { error = ex.Message });
            }
        }

        [HttpGet("{dashboardId}/telegram/settings")]
        [Authorize]
        public async Task<IActionResult> GetTelegramSettings(int dashboardId)
        {
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return NotFound();
            if (dash.UserId != GetUserId()) return Forbid();

            var integration = await _db.Integrations.AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Telegram");

            var config = TelegramService.ParseConfig(integration?.ConfigJson);
            var recentChats = _tgService.GetRecentChatNames(dashboardId);

            return Ok(new TelegramSettingsDto
            {
                IsConfigured = !string.IsNullOrEmpty(config.Session),
                Aliases = config.Aliases ?? new List<TelegramChatAliasDto>(),
                RecentChats = recentChats
            });
        }

        [HttpPut("{dashboardId}/telegram/settings")]
        [Authorize]
        public async Task<IActionResult> SaveTelegramSettings(int dashboardId, [FromBody] UpdateTelegramSettingsDto dto)
        {
            var dash = await _db.Dashboards.FirstOrDefaultAsync(d => d.Id == dashboardId && d.UserId == GetUserId());
            if (dash == null) return Forbid();

            var integration = await _db.Integrations.FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Telegram");
            if (integration == null)
            {
                integration = new Integration { DashboardId = dashboardId, Type = "Telegram" };
                _db.Integrations.Add(integration);
            }

            var config = TelegramService.ParseConfig(integration.ConfigJson);
            config.Aliases = (dto.Aliases ?? new List<TelegramChatAliasDto>())
                .Where(a => !string.IsNullOrWhiteSpace(a.OriginalName))
                .Select(a => new TelegramChatAliasDto
                {
                    OriginalName = a.OriginalName.Trim(),
                    AliasName = a.AliasName?.Trim() ?? string.Empty,
                    HideText = a.HideText
                })
                .ToList();

            integration.ConfigJson = JsonConvert.SerializeObject(config);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "telegram");
            return Ok(new { success = true });
        }

        [HttpGet("{dashboardId}/telegram/messages")]
        public async Task<IActionResult> GetTgMessages(int dashboardId)
        {
            if (!await CanRead(dashboardId))
                return GetUserId() == 0 ? Unauthorized() : Forbid();

            var integration = await _db.Integrations
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Telegram");

            if (integration == null) return Ok(new { notConfigured = true });

            var result = await _tgService.GetUnreadMessagesAsync(dashboardId);
            return Ok(result);
        }

        // --- CRYPTO ---
        [HttpGet("{dashboardId}/crypto/settings")]
        public async Task<IActionResult> GetCryptoSettings(int dashboardId)
        {
            if (!await CanRead(dashboardId))
                return GetUserId() == 0 ? Unauthorized() : Forbid();

            var integration = await _db.Integrations
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Crypto");

            if (integration == null || string.IsNullOrEmpty(integration.ConfigJson))
                return Ok(new CryptoConfigDto(new List<string> { "bitcoin", "ethereum", "the-open-network" }));

            try
            {
                var config = JsonConvert.DeserializeObject<CryptoConfigDto>(integration.ConfigJson);
                return Ok(config);
            }
            catch
            {
                return Ok(new CryptoConfigDto(new List<string>()));
            }
        }

        [HttpPut("{dashboardId}/crypto/settings")]
        [Authorize]
        public async Task<IActionResult> SaveCryptoSettings(int dashboardId, [FromBody] CryptoConfigDto dto)
        {
            var dash = await _db.Dashboards.FirstOrDefaultAsync(d => d.Id == dashboardId && d.UserId == GetUserId());
            if (dash == null) return Forbid();

            var integration = await _db.Integrations.FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Crypto");
            if (integration == null)
            {
                integration = new Integration { DashboardId = dashboardId, Type = "Crypto" };
                _db.Integrations.Add(integration);
            }

            integration.ConfigJson = JsonConvert.SerializeObject(dto);
            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }

        // --- FIAT (FOREX) ---
        [HttpGet("{dashboardId}/fiat/settings")]
        public async Task<IActionResult> GetFiatSettings(int dashboardId)
        {
            if (!await CanRead(dashboardId))
                return GetUserId() == 0 ? Unauthorized() : Forbid();

            var integration = await _db.Integrations
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Fiat");

            if (integration == null || string.IsNullOrEmpty(integration.ConfigJson))
                return Ok(new FiatConfigDto("USD", new List<string> { "EUR", "RUB" }));

            try
            {
                var config = JsonConvert.DeserializeObject<FiatConfigDto>(integration.ConfigJson);
                return Ok(config);
            }
            catch
            {
                return Ok(new FiatConfigDto("USD", new List<string>()));
            }
        }

        [HttpPut("{dashboardId}/fiat/settings")]
        [Authorize]
        public async Task<IActionResult> SaveFiatSettings(int dashboardId, [FromBody] FiatConfigDto dto)
        {
            var dash = await _db.Dashboards.FirstOrDefaultAsync(d => d.Id == dashboardId && d.UserId == GetUserId());
            if (dash == null) return Forbid();

            var integration = await _db.Integrations.FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Fiat");
            if (integration == null)
            {
                integration = new Integration { DashboardId = dashboardId, Type = "Fiat" };
                _db.Integrations.Add(integration);
            }

            integration.ConfigJson = JsonConvert.SerializeObject(dto);
            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }

        // --- EMAIL ---
        [HttpGet("{dashboardId}/email/settings")]
        [Authorize]
        public async Task<IActionResult> GetEmailSettings(int dashboardId)
        {
            var dash = await _db.Dashboards.AsNoTracking().FirstOrDefaultAsync(d => d.Id == dashboardId);
            if (dash == null) return NotFound();
            if (dash.UserId != GetUserId()) return Forbid();

            var integration = await _db.Integrations.AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Email");

            if (integration == null || string.IsNullOrEmpty(integration.ConfigJson))
            {
                return Ok(new EmailSettingsViewDto(
                    Host: "",
                    Port: 993,
                    UseSsl: true,
                    Username: "",
                    HasPassword: false,
                    Protocol: "IMAP",
                    Mailbox: "INBOX",
                    AllowSelfSigned: false,
                    ExcludeSenderRegex: "",
                    ExcludeSubjectRegex: "",
                    LinkTemplate: "",
                    Pop3FetchLimit: 15,
                    Pop3SeenRetentionDays: 30,
                    UseStartTls: false
                ));
            }

            var cfg = JsonConvert.DeserializeObject<EmailConfigDto>(integration.ConfigJson) ?? new EmailConfigDto();

            // Никогда не возвращаем пароль в открытом виде
            return Ok(new EmailSettingsViewDto(
                Host: cfg.Host ?? "",
                Port: cfg.Port > 0 ? cfg.Port : 993,
                UseSsl: cfg.UseSsl,
                Username: cfg.Username ?? "",
                HasPassword: !string.IsNullOrEmpty(cfg.Password),
                Protocol: string.IsNullOrWhiteSpace(cfg.Protocol) ? "IMAP" : cfg.Protocol,
                Mailbox: string.IsNullOrWhiteSpace(cfg.Mailbox) ? "INBOX" : cfg.Mailbox,
                AllowSelfSigned: cfg.AllowSelfSigned,
                ExcludeSenderRegex: cfg.ExcludeSenderRegex ?? "",
                ExcludeSubjectRegex: cfg.ExcludeSubjectRegex ?? "",
                LinkTemplate: cfg.LinkTemplate ?? "",
                Pop3FetchLimit: cfg.Pop3FetchLimit > 0 ? cfg.Pop3FetchLimit : 15,
                Pop3SeenRetentionDays: cfg.Pop3SeenRetentionDays > 0 ? cfg.Pop3SeenRetentionDays : 30,
                UseStartTls: cfg.UseStartTls
            ));
        }

        [HttpGet("{dashboardId}/email/client-info")]
        public async Task<IActionResult> GetEmailClientInfo(int dashboardId)
        {
            if (!await CanRead(dashboardId))
                return GetUserId() == 0 ? Unauthorized() : Forbid();

            var integration = await _db.Integrations.AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Email");

            if (integration == null || string.IsNullOrEmpty(integration.ConfigJson))
                return Ok(new { host = "", protocol = "IMAP", linkTemplate = "" });

            var cfg = JsonConvert.DeserializeObject<EmailConfigDto>(integration.ConfigJson) ?? new EmailConfigDto();
            return Ok(new
            {
                host = cfg.Host ?? "",
                protocol = string.IsNullOrWhiteSpace(cfg.Protocol) ? "IMAP" : cfg.Protocol,
                linkTemplate = cfg.LinkTemplate ?? ""
            });
        }

        [HttpPut("{dashboardId}/email/settings")]
        [Authorize]
        public async Task<IActionResult> SaveEmailSettings(int dashboardId, [FromBody] EmailConfigDto dto)
        {
            var dash = await _db.Dashboards.FirstOrDefaultAsync(d => d.Id == dashboardId && d.UserId == GetUserId());
            if (dash == null) return Forbid();

            var integration = await _db.Integrations.FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Email");
            string existingPassword = "";

            if (integration == null)
            {
                integration = new Integration { DashboardId = dashboardId, Type = "Email" };
                _db.Integrations.Add(integration);
            }
            else if (!string.IsNullOrEmpty(integration.ConfigJson))
            {
                try
                {
                    var oldCfg = JsonConvert.DeserializeObject<EmailConfigDto>(integration.ConfigJson);
                    existingPassword = oldCfg?.Password ?? "";
                }
                catch { }
            }

            var protocol = string.IsNullOrWhiteSpace(dto.Protocol) ? "IMAP" : dto.Protocol.ToUpperInvariant();
            var useStartTls = protocol == "POP3" && dto.UseStartTls;

            var finalDto = dto with
            {
                Password = string.IsNullOrEmpty(dto.Password) ? existingPassword : dto.Password,
                Protocol = protocol,
                Mailbox = string.IsNullOrWhiteSpace(dto.Mailbox) ? "INBOX" : dto.Mailbox,
                Pop3FetchLimit = dto.Pop3FetchLimit > 0 ? dto.Pop3FetchLimit : 15,
                Pop3SeenRetentionDays = dto.Pop3SeenRetentionDays > 0 ? dto.Pop3SeenRetentionDays : 30,
                UseStartTls = useStartTls,
                UseSsl = useStartTls ? false : dto.UseSsl
            };

            integration.ConfigJson = JsonConvert.SerializeObject(finalDto);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "email");
            return Ok(new { success = true });
        }

        [HttpGet("{dashboardId}/email/messages")]
        public async Task<IActionResult> GetEmails(int dashboardId)
        {
            if (!await CanRead(dashboardId))
                return GetUserId() == 0 ? Unauthorized() : Forbid();

            var result = await _emailService.GetUnreadEmailsAsync(dashboardId);
            return Ok(result);
        }

        [HttpPost("{dashboardId}/email/seen")]
        [Authorize]
        public async Task<IActionResult> MarkEmailSeen(int dashboardId, [FromBody] MarkEmailSeenDto dto)
        {
            if (!await CanEdit(dashboardId)) return Forbid();
            if (string.IsNullOrWhiteSpace(dto.Uid)) return BadRequest("Uid required");

            await _emailService.MarkPop3SeenAsync(dashboardId, dto.Uid);
            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "email");
            return Ok(new { success = true });
        }

        // --- WEB SCRAPER ---
        [HttpGet("{dashboardId}/webscraper/settings")]
        [Authorize]
        public async Task<IActionResult> GetWebScraperSettings(int dashboardId)
        {
            if (!await CanRead(dashboardId)) return Forbid();

            var integration = await _db.Integrations
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "WebScraper");

            if (integration == null || string.IsNullOrEmpty(integration.ConfigJson))
                return Ok(new WebScraperConfigDto());

            return Content(integration.ConfigJson, "application/json");
        }

        [HttpPut("{dashboardId}/webscraper/settings")]
        [Authorize]
        public async Task<IActionResult> SaveWebScraperSettings(int dashboardId, [FromBody] WebScraperConfigDto dto)
        {
            var dash = await _db.Dashboards
                .FirstOrDefaultAsync(d => d.Id == dashboardId && d.UserId == GetUserId());

            if (dash == null) return Forbid();

            var integration = await _db.Integrations
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "WebScraper");

            if (integration == null)
            {
                integration = new Integration { DashboardId = dashboardId, Type = "WebScraper" };
                _db.Integrations.Add(integration);
            }

            integration.ConfigJson = JsonConvert.SerializeObject(dto);
            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }
    }
}