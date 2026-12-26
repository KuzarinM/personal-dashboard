using DashboardApi.Data.Models;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using NLog;
using System.Text;

namespace DashboardApi.Data
{
    /// <summary>
    /// Идемпотентный backfill нормализованных таблиц настроек интеграций из полиморфной таблицы Integrations.ConfigJson.
    /// Этап 1 нормализации: таблица Integrations НЕ удаляется и НЕ изменяется — только читается.
    /// Запускается при старте приложения после db.Database.Migrate().
    /// </summary>
    public static class IntegrationsDataMigrator
    {
        private static readonly Logger Log = LogManager.GetCurrentClassLogger();

        public static async Task<string> MigrateAsync(AppDbContext db)
        {
            var dashboardIds = new HashSet<int>(await db.Dashboards.AsNoTracking().Select(d => d.Id).ToListAsync());
            var users = await db.Users.AsNoTracking().Select(u => new { u.Id, u.Username }).ToListAsync();
            var userLookup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in users)
            {
                if (!userLookup.ContainsKey(u.Username))
                    userLookup[u.Username] = u.Id;
            }

            var integrations = await db.Integrations.AsNoTracking()
                .OrderByDescending(i => i.Id)
                .ToListAsync();

            var processed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var counts = new Dictionary<string, int>();
            var warnings = new List<string>();
            foreach (var t in new[] { "Email", "Telegram", "Weather", "Crypto", "Fiat", "WebScraper", "UserStatus" })
                counts[t] = 0;
            int skippedExisting = 0;
            int skippedUnknown = 0;
            int skippedInvalid = 0;
            int skippedDuplicate = 0;
            int skippedOrphan = 0;

            using var tx = await db.Database.BeginTransactionAsync();

            foreach (var integration in integrations)
            {
                var type = (integration.Type ?? "").Trim();
                if (string.IsNullOrEmpty(type))
                {
                    skippedInvalid++;
                    warnings.Add($"Integration Id={integration.Id}: пустой Type — пропущен.");
                    continue;
                }

                var key = $"{integration.DashboardId}|{type}";
                if (!processed.Add(key))
                {
                    skippedDuplicate++;
                    warnings.Add($"Integration Id={integration.Id}: дубликат пары (DashboardId={integration.DashboardId}, Type={type}) — использована последняя (актуальная) запись по Id.");
                    continue;
                }

                if (!dashboardIds.Contains(integration.DashboardId))
                {
                    skippedOrphan++;
                    warnings.Add($"Integration Id={integration.Id}: DashboardId={integration.DashboardId} не найден в Dashboards — пропущен.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(integration.ConfigJson))
                {
                    skippedInvalid++;
                    warnings.Add($"Integration Id={integration.Id} (Type={type}): пустой ConfigJson — пропущен.");
                    continue;
                }

                try
                {
                    switch (type.ToLowerInvariant())
                    {
                        case "email":
                            if (await MigrateEmailAsync(db, integration.DashboardId, integration.ConfigJson)) counts["Email"]++; else skippedExisting++;
                            break;
                        case "telegram":
                            if (await MigrateTelegramAsync(db, integration.DashboardId, integration.ConfigJson, warnings)) counts["Telegram"]++; else skippedExisting++;
                            break;
                        case "weather":
                            if (await MigrateWeatherAsync(db, integration.DashboardId, integration.ConfigJson)) counts["Weather"]++; else skippedExisting++;
                            break;
                        case "crypto":
                            if (await MigrateCryptoAsync(db, integration.DashboardId, integration.ConfigJson)) counts["Crypto"]++; else skippedExisting++;
                            break;
                        case "fiat":
                            if (await MigrateFiatAsync(db, integration.DashboardId, integration.ConfigJson)) counts["Fiat"]++; else skippedExisting++;
                            break;
                        case "webscraper":
                            if (await MigrateWebScraperAsync(db, integration.DashboardId, integration.ConfigJson)) counts["WebScraper"]++; else skippedExisting++;
                            break;
                        case "userstatus":
                            if (await MigrateUserStatusAsync(db, integration.DashboardId, integration.ConfigJson, userLookup, warnings)) counts["UserStatus"]++; else skippedExisting++;
                            break;
                        default:
                            skippedUnknown++;
                            warnings.Add($"Integration Id={integration.Id}: неизвестный Type \"{type}\" — пропущен.");
                            break;
                    }
                }
                catch (JsonException ex)
                {
                    skippedInvalid++;
                    warnings.Add($"Integration Id={integration.Id} (Type={type}): некорректный JSON — {ex.Message}");
                }
            }

            await tx.CommitAsync();

            var sb = new StringBuilder();
            sb.Append($"Email={counts["Email"]}, Telegram={counts["Telegram"]}, Weather={counts["Weather"]}, " +
                      $"Crypto={counts["Crypto"]}, Fiat={counts["Fiat"]}, WebScraper={counts["WebScraper"]}, " +
                      $"UserStatus={counts["UserStatus"]}; " +
                      $"пропущено(уже мигрировано)={skippedExisting}, неинформативно={skippedInvalid}, " +
                      $"неизвестный тип={skippedUnknown}, дубликат={skippedDuplicate}, сирота={skippedOrphan}");
            if (warnings.Count > 0)
                sb.Append($"; предупреждений={warnings.Count}");

            foreach (var w in warnings)
                Log.Warn("IntegrationsDataMigrator: {Warning}", w);

            return sb.ToString();
        }

        #region Типизированные DTO (маппинг PascalCase JSON из Integrations.ConfigJson)

        private class EmailConfig
        {
            public string Host { get; set; } = "";
            public int Port { get; set; } = 993;
            public bool UseSsl { get; set; } = true;
            public string Username { get; set; } = "";
            public string Password { get; set; } = "";
            public string Protocol { get; set; } = "IMAP";
            public string Mailbox { get; set; } = "INBOX";
            public bool AllowSelfSigned { get; set; } = false;
            public string? ExcludeSenderRegex { get; set; }
            public string? ExcludeSubjectRegex { get; set; }
            public string? LinkTemplate { get; set; }
            public int Pop3FetchLimit { get; set; } = 15;
            public int Pop3SeenRetentionDays { get; set; } = 30;
            public bool UseStartTls { get; set; } = false;
        }

        private class TelegramConfig
        {
            public string? Session { get; set; }
            public bool Active { get; set; }
            public List<TelegramAlias> Aliases { get; set; } = new();

            public class TelegramAlias
            {
                public string OriginalName { get; set; } = "";
                public string AliasName { get; set; } = "";
                public bool HideText { get; set; } = false;
            }
        }

        private class WeatherConfig
        {
            public double Latitude { get; set; }
            public double Longitude { get; set; }
            public string CityName { get; set; } = "";
        }

        private class CryptoConfig
        {
            public List<string> Coins { get; set; } = new();
        }

        private class FiatConfig
        {
            public string BaseCurrency { get; set; } = "";
            public List<string> Targets { get; set; } = new();
            public bool UseInverse { get; set; } = false;
        }

        private class WebScraperConfig
        {
            public string InterestsPrompt { get; set; } = "";
            public List<WebScraperTarget> Targets { get; set; } = new();

            public class WebScraperTarget
            {
                public string Name { get; set; } = "";
                public string Url { get; set; } = "";
                public string TargetType { get; set; } = "HTML";
                public bool Enabled { get; set; } = true;
            }
        }

        private class UserStatusConfig
        {
            public List<string> ExtraUsers { get; set; } = new();
        }

        #endregion

        #region Перенос по типам

        private static async Task<bool> MigrateEmailAsync(AppDbContext db, int dashboardId, string configJson)
        {
            if (await db.EmailSettings.AnyAsync(s => s.DashboardId == dashboardId))
                return false; // уже мигрировано

            var cfg = JsonConvert.DeserializeObject<EmailConfig>(configJson) ?? new EmailConfig();

            // SecurityMode: UseStartTls приоритетнее UseSsl (старые записи без UseStartTls получают поведение UseSsl)
            var securityMode = cfg.UseStartTls ? "StartTls" : (cfg.UseSsl ? "SslOnConnect" : "None");
            var protocol = string.IsNullOrWhiteSpace(cfg.Protocol) ? "IMAP" : cfg.Protocol.Trim().ToUpperInvariant();
            var isPop3 = string.Equals(protocol, "POP3", StringComparison.OrdinalIgnoreCase);

            // Фолбек порта зависит от протокола и режима шифрования
            var port = cfg.Port;
            if (port <= 0)
            {
                port = !isPop3 ? 993 : (securityMode == "SslOnConnect" ? 995 : 110);
            }

            db.EmailSettings.Add(new EmailSettings
            {
                DashboardId = dashboardId,
                Protocol = protocol,
                Host = cfg.Host ?? "",
                Port = port,
                SecurityMode = securityMode,
                AllowSelfSigned = cfg.AllowSelfSigned,
                Username = cfg.Username ?? "",
                Password = cfg.Password ?? "",
                Mailbox = string.IsNullOrWhiteSpace(cfg.Mailbox) ? "INBOX" : cfg.Mailbox,
                FetchLimit = cfg.Pop3FetchLimit > 0 ? cfg.Pop3FetchLimit : 15,
                Pop3SeenRetentionDays = cfg.Pop3SeenRetentionDays > 0 ? cfg.Pop3SeenRetentionDays : 30,
                ExcludeSenderRegex = NullIfEmpty(cfg.ExcludeSenderRegex),
                ExcludeSubjectRegex = NullIfEmpty(cfg.ExcludeSubjectRegex),
                LinkTemplate = NullIfEmpty(cfg.LinkTemplate),
            });

            await db.SaveChangesAsync();
            return true;
        }

        private static async Task<bool> MigrateTelegramAsync(AppDbContext db, int dashboardId, string configJson, List<string> warnings)
        {
            if (await db.TelegramSettings.AnyAsync(s => s.DashboardId == dashboardId))
                return false;

            var cfg = JsonConvert.DeserializeObject<TelegramConfig>(configJson) ?? new TelegramConfig();

            var validAliases = new List<TelegramConfig.TelegramAlias>();
            var seenOriginals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var alias in cfg.Aliases ?? new List<TelegramConfig.TelegramAlias>())
            {
                if (alias == null)
                    continue;
                var originalName = (alias.OriginalName ?? "").Trim();
                if (originalName.Length == 0 || !seenOriginals.Add(originalName))
                    continue; // пустое имя или дедуп по OriginalName
                validAliases.Add(new TelegramConfig.TelegramAlias
                {
                    OriginalName = originalName,
                    AliasName = (alias.AliasName ?? "").Trim(),
                    HideText = alias.HideText,
                });
            }

            var session = NullIfEmpty(cfg.Session);
            if (session == null && validAliases.Count == 0)
            {
                Log.Warn("IntegrationsDataMigrator: Integration Telegram (DashboardId={DashboardId}) — пустая Session и нет валидных alias, пропущен.", dashboardId);
                warnings.Add($"Integration Telegram (DashboardId={dashboardId}): пустая Session и нет валидных alias — пропущен.");
                return false;
            }

            var settings = new TelegramSettings
            {
                DashboardId = dashboardId,
                Session = session,
                IsActive = cfg.Active,
            };
            db.TelegramSettings.Add(settings);
            await db.SaveChangesAsync(); // чтобы получить Id для дочерних alias

            foreach (var alias in validAliases)
            {
                db.TelegramChatAliases.Add(new TelegramChatAlias
                {
                    TelegramSettingsId = settings.Id,
                    OriginalName = alias.OriginalName,
                    AliasName = alias.AliasName,
                    HideText = alias.HideText,
                });
            }

            await db.SaveChangesAsync();
            return true;
        }
        private static async Task<bool> MigrateWeatherAsync(AppDbContext db, int dashboardId, string configJson)
        {
            if (await db.WeatherSettings.AnyAsync(s => s.DashboardId == dashboardId))
                return false;

            var cfg = JsonConvert.DeserializeObject<WeatherConfig>(configJson);
            if (cfg == null)
                return false;

            db.WeatherSettings.Add(new WeatherSettings
            {
                DashboardId = dashboardId,
                Latitude = cfg.Latitude,
                Longitude = cfg.Longitude,
                CityName = cfg.CityName ?? "",
            });

            await db.SaveChangesAsync();
            return true;
        }

        private static async Task<bool> MigrateCryptoAsync(AppDbContext db, int dashboardId, string configJson)
        {
            if (await db.CryptoWatchlistItems.AnyAsync(s => s.DashboardId == dashboardId))
                return false;

            var cfg = JsonConvert.DeserializeObject<CryptoConfig>(configJson);
            if (cfg == null || cfg.Coins == null)
                return false;

            var added = false;
            var seenCoins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var order = 0;
            foreach (var rawCoinId in cfg.Coins)
            {
                var coinId = (rawCoinId ?? "").Trim();
                if (coinId.Length == 0 || !seenCoins.Add(coinId))
                    continue; // пустой CoinId или дедуп
                db.CryptoWatchlistItems.Add(new CryptoWatchlistItem
                {
                    DashboardId = dashboardId,
                    CoinId = coinId,
                    SortOrder = order++,
                });
                added = true;
            }

            if (!added)
                return false; // фактически не добавлено ни одной строки

            await db.SaveChangesAsync();
            return true;
        }

        private static async Task<bool> MigrateFiatAsync(AppDbContext db, int dashboardId, string configJson)
        {
            if (await db.FiatSettings.AnyAsync(s => s.DashboardId == dashboardId))
                return false;

            var cfg = JsonConvert.DeserializeObject<FiatConfig>(configJson);
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.BaseCurrency))
                return false;

            var baseCurrency = cfg.BaseCurrency.Trim().ToUpperInvariant();

            var settings = new FiatSettings
            {
                DashboardId = dashboardId,
                BaseCurrency = baseCurrency,
                UseInverse = cfg.UseInverse,
            };
            db.FiatSettings.Add(settings);
            await db.SaveChangesAsync();

            var order = 0;
            var seenCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawCode in cfg.Targets ?? new List<string>())
            {
                var code = (rawCode ?? "").Trim().ToUpperInvariant();
                if (code.Length == 0 || code == baseCurrency || !seenCodes.Add(code))
                    continue; // пустой, дубликат базовой валюты или повтор кода
                db.FiatTargetCurrencies.Add(new FiatTargetCurrency
                {
                    FiatSettingsId = settings.Id,
                    CurrencyCode = code,
                    SortOrder = order++,
                });
            }

            await db.SaveChangesAsync();
            return true;
        }
        private static async Task<bool> MigrateWebScraperAsync(AppDbContext db, int dashboardId, string configJson)
        {
            if (await db.WebScraperSettings.AnyAsync(s => s.DashboardId == dashboardId))
                return false;

            var cfg = JsonConvert.DeserializeObject<WebScraperConfig>(configJson) ?? new WebScraperConfig();

            var settings = new WebScraperSettings
            {
                DashboardId = dashboardId,
                InterestsPrompt = cfg.InterestsPrompt ?? "",
            };
            db.WebScraperSettings.Add(settings);
            await db.SaveChangesAsync();

            foreach (var target in cfg.Targets ?? new List<WebScraperConfig.WebScraperTarget>())
            {
                if (target == null)
                    continue;
                var url = (target.Url ?? "").Trim();
                if (url.Length == 0)
                    continue;
                db.WebScraperTargets.Add(new WebScraperTarget
                {
                    WebScraperSettingsId = settings.Id,
                    Name = (target.Name ?? "").Trim(),
                    Url = url,
                    TargetType = string.IsNullOrWhiteSpace(target.TargetType) ? "HTML" : target.TargetType.Trim().ToUpperInvariant(),
                    IsEnabled = target.Enabled,
                });
            }

            await db.SaveChangesAsync();
            return true;
        }

        private static async Task<bool> MigrateUserStatusAsync(
            AppDbContext db, int dashboardId, string configJson,
            Dictionary<string, int> userLookup, List<string> warnings)
        {
            if (await db.UserStatusWatchlistItems.AnyAsync(s => s.DashboardId == dashboardId))
                return false;

            var cfg = JsonConvert.DeserializeObject<UserStatusConfig>(configJson);
            if (cfg == null || cfg.ExtraUsers == null)
                return false;

            var added = false;
            foreach (var rawUsername in cfg.ExtraUsers)
            {
                var username = (rawUsername ?? "").Trim();
                if (username.Length == 0)
                    continue;

                if (!userLookup.TryGetValue(username, out var userId))
                {
                    warnings.Add($"Integration UserStatus (DashboardId={dashboardId}): пользователь \"{username}\" не найден в Users — пропущен.");
                    continue;
                }

                var alreadyAdded = db.UserStatusWatchlistItems.Local.Any(w =>
                    w.DashboardId == dashboardId && w.WatchedUserId == userId);
                if (alreadyAdded)
                    continue; // дедуп внутри одной конфигурации

                db.UserStatusWatchlistItems.Add(new UserStatusWatchlistItem
                {
                    DashboardId = dashboardId,
                    WatchedUserId = userId,
                });
                added = true;
            }

            if (!added)
                return false; // фактически не добавлено ни одной строки

            await db.SaveChangesAsync();
            return true;
        }

        private static string? NullIfEmpty(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        #endregion
    }
}