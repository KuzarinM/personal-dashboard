
using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Integrations;
using Jering.Javascript.NodeJS;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System.Collections.Concurrent;
using System.Text.Json;

namespace DashboardApi.Services
{
    public class NodeAuthResponse
    {
        public string status { get; set; } = string.Empty;
        public string session { get; set; } = string.Empty;
        public string error { get; set; } = string.Empty;
    }

    public class TelegramMessageItem
    {
        [JsonProperty("id")]
        [System.Text.Json.Serialization.JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonProperty("name")]
        [System.Text.Json.Serialization.JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("count")]
        [System.Text.Json.Serialization.JsonPropertyName("count")]
        public int Count { get; set; }

        [JsonProperty("message")]
        [System.Text.Json.Serialization.JsonPropertyName("message")]
        public string Message { get; set; } = string.Empty;

        [JsonProperty("date")]
        [System.Text.Json.Serialization.JsonPropertyName("date")]
        public long Date { get; set; }

        [JsonProperty("isNew")]
        [System.Text.Json.Serialization.JsonPropertyName("isNew")]
        public bool IsNew { get; set; }
    }

    public class TelegramService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly INodeJSService _nodeService;
        private readonly string _scriptPath;
        private readonly ConcurrentDictionary<int, List<string>> _recentChatsCache = new();

        public TelegramService(IServiceScopeFactory scopeFactory, INodeJSService nodeService)
        {
            _scopeFactory = scopeFactory;
            _nodeService = nodeService;
            _scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NodeScripts", "telegram.js");
            if (!File.Exists(_scriptPath))
            {
                _scriptPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "NodeScripts", "telegram.js");
            }
        }

        private async Task<T?> InvokeJsAsync<T>(string action, int dashboardId, Dictionary<string, object>? payload = null)
        {
            var argsMap = new Dictionary<string, object>
            {
                { "action", action },
                { "dashboardId", dashboardId },
                { "payload", payload ?? new Dictionary<string, object>() }
            };

            return await _nodeService.InvokeFromFileAsync<T>(_scriptPath, args: new object[] { argsMap });
        }

        public static TelegramConfigData ParseConfig(string? configJson)
        {
            if (string.IsNullOrWhiteSpace(configJson))
                return new TelegramConfigData();

            try
            {
                return JsonConvert.DeserializeObject<TelegramConfigData>(configJson) ?? new TelegramConfigData();
            }
            catch
            {
                return new TelegramConfigData();
            }
        }

        public List<string> GetRecentChatNames(int dashboardId)
        {
            return _recentChatsCache.TryGetValue(dashboardId, out var names)
                ? names.ToList()
                : new List<string>();
        }

        public async Task<object> GetUnreadMessagesAsync(int dashboardId)
        {
            TelegramConfigData config;
            using (var scope = _scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var integration = await db.Integrations.AsNoTracking()
                    .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Telegram");

                config = ParseConfig(integration?.ConfigJson);
            }

            if (string.IsNullOrEmpty(config.Session))
                return new { notConfigured = true };

            try
            {
                var raw = await InvokeJsAsync<JsonElement>("getMessages", dashboardId, new() { { "session", config.Session } });

                if (raw.ValueKind == JsonValueKind.Object)
                {
                    if (raw.TryGetProperty("notConfigured", out var nc) && nc.GetBoolean())
                        return new { notConfigured = true };
                    return raw;
                }

                if (raw.ValueKind != JsonValueKind.Array)
                    return new List<TelegramMessageItem>();

                var items = System.Text.Json.JsonSerializer.Deserialize<List<TelegramMessageItem>>(
                    raw.GetRawText(),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
                ) ?? new List<TelegramMessageItem>();

                // Сохраняем оригинальные названия для подсказок в UI настроек
                var distinctNames = items
                    .Select(i => i.Name)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (distinctNames.Any())
                {
                    _recentChatsCache.AddOrUpdate(dashboardId, distinctNames, (_, existing) =>
                        existing.Concat(distinctNames)
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .Take(50)
                                .ToList());
                }

                // Применяем маскирование на сервере (без учёта регистра, по полному названию)
                if (config.Aliases != null && config.Aliases.Any())
                {
                    foreach (var item in items)
                    {
                        var mask = config.Aliases.FirstOrDefault(a =>
                            !string.IsNullOrWhiteSpace(a.OriginalName) &&
                            item.Name.Trim().Equals(a.OriginalName.Trim(), StringComparison.OrdinalIgnoreCase));

                        if (mask != null)
                        {
                            if (!string.IsNullOrWhiteSpace(mask.AliasName))
                                item.Name = mask.AliasName.Trim();

                            if (mask.HideText)
                                item.Message = "[Hidden]";
                        }
                    }
                }

                return items;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[NodeJS] Error: {ex.Message}");
                if (ex.Message.Contains("AUTH_KEY_UNREGISTERED") || ex.Message.Contains("401"))
                {
                    return new { notConfigured = true };
                }
                return new { error = "Internal error" };
            }
        }

        public async Task<string> StartAuthAsync(int dashboardId, string phone)
        {
            var payload = new Dictionary<string, object> { { "phone", phone } };
            var res = await InvokeJsAsync<NodeAuthResponse>("auth_start", dashboardId, payload);
            return res?.status ?? "ERROR";
        }

        public async Task<string> CompleteAuthAsync(int dashboardId, string code, string? password = null)
        {
            var payload = new Dictionary<string, object>
            {
                { "code", code },
                { "password", password ?? string.Empty }
            };

            var res = await InvokeJsAsync<NodeAuthResponse>("auth_complete", dashboardId, payload);

            if (res?.status == "SUCCESS")
            {
                await SaveSession(dashboardId, res.session);
                return "SUCCESS";
            }

            return res?.status ?? "ERROR";
        }

        private async Task SaveSession(int dashboardId, string session)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var item = await db.Integrations.FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.Type == "Telegram");
            if (item == null)
            {
                item = new Integration { DashboardId = dashboardId, Type = "Telegram" };
                db.Integrations.Add(item);
            }

            // Сохраняем существующие Aliases при переавторизации
            var existing = ParseConfig(item.ConfigJson);
            existing.Session = session;
            existing.Active = true;

            item.ConfigJson = JsonConvert.SerializeObject(existing);
            item.SessionData = null;
            await db.SaveChangesAsync();
        }
    }
}