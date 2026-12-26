using DashboardApi.Data;
using DashboardApi.Data.Models;
using DashboardApi.DTOs.Redmine;
using DashboardApi.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Newtonsoft.Json;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DashboardApi.Services
{
    public class RedmineService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IHttpClientFactory _httpFactory;
        private readonly IHubContext<NotificationHub> _hub;
        private readonly ILogger<RedmineService> _logger;

        public RedmineService(
            IServiceScopeFactory scopeFactory,
            IHttpClientFactory httpFactory,
            IHubContext<NotificationHub> hub,
            ILogger<RedmineService> logger)
        {
            _scopeFactory = scopeFactory;
            _httpFactory = httpFactory;
            _hub = hub;
            _logger = logger;
        }

        // ==========================================
        // ТОЛЬКО READ-ONLY GET ЗАПРОСЫ В REDMINE
        // ==========================================
        private async Task<JsonDocument> GetRedmineJsonAsync(string baseUrl, string apiToken, string relativePath, CancellationToken ct = default)
        {
            var cleanBase = baseUrl.Trim().TrimEnd('/');
            var url = $"{cleanBase}/{relativePath.TrimStart('/')}";

            using var client = _httpFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(15);

            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Add("X-Redmine-API-Key", apiToken);
            req.Headers.Add("Accept", "application/json");

            using var res = await client.SendAsync(req, ct);
            var body = await res.Content.ReadAsStringAsync(ct);

            if (!res.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Redmine HTTP {(int)res.StatusCode}: {body.Substring(0, Math.Min(200, body.Length))}");
            }

            return JsonDocument.Parse(body);
        }

        // ==========================================
        // ТЕСТ ПОДКЛЮЧЕНИЯ И СИНХРОНИЗАЦИЯ СПРАВОЧНИКОВ
        // ==========================================
        public async Task<(int UserId, string Username, int StatusCount, int ProjectCount)> SyncDictionariesAsync(int dashboardId, CancellationToken ct = default)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var settings = await db.RedmineSettings
                .Include(s => s.StatusMaps)
                .Include(s => s.Projects)
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId, ct);

            if (settings == null || string.IsNullOrWhiteSpace(settings.BaseUrl) || string.IsNullOrWhiteSpace(settings.ApiToken))
                throw new InvalidOperationException("Redmine BaseUrl or ApiToken is not configured.");

            // 1. Текущий пользователь (/users/current.json)
            using var userDoc = await GetRedmineJsonAsync(settings.BaseUrl, settings.ApiToken, "users/current.json", ct);
            var userEl = userDoc.RootElement.GetProperty("user");
            var rmUserId = userEl.GetProperty("id").GetInt32();
            var first = userEl.TryGetProperty("firstname", out var fn) ? fn.GetString() : "";
            var last = userEl.TryGetProperty("lastname", out var ln) ? ln.GetString() : "";
            var login = userEl.TryGetProperty("login", out var lg) ? lg.GetString() : "";
            var displayName = $"{first} {last}".Trim();
            if (string.IsNullOrWhiteSpace(displayName)) displayName = login ?? $"User #{rmUserId}";

            settings.CurrentRedmineUserId = rmUserId;
            settings.CurrentRedmineUsername = displayName;

            // 2. Статусы (/issue_statuses.json)
            using var statusDoc = await GetRedmineJsonAsync(settings.BaseUrl, settings.ApiToken, "issue_statuses.json", ct);
            var existingStatuses = settings.StatusMaps.ToDictionary(x => x.RedmineStatusId);
            int statusCount = 0;

            if (statusDoc.RootElement.TryGetProperty("issue_statuses", out var statusesEl))
            {
                foreach (var st in statusesEl.EnumerateArray())
                {
                    var stId = st.GetProperty("id").GetInt32();
                    var stName = st.GetProperty("name").GetString() ?? $"Status #{stId}";
                    var isClosed = st.TryGetProperty("is_closed", out var ic) && ic.ValueKind == JsonValueKind.True;
                    statusCount++;

                    if (existingStatuses.TryGetValue(stId, out var map))
                    {
                        map.StatusName = stName;
                        map.IsClosed = isClosed;
                    }
                    else
                    {
                        db.RedmineStatusMaps.Add(new RedmineStatusMap
                        {
                            RedmineSettingsId = settings.Id,
                            RedmineStatusId = stId,
                            StatusName = stName,
                            IsClosed = isClosed,
                            Zone = "Gray"
                        });
                    }
                }
            }

            // 3. Проекты (/projects.json с пагинацией)
            var loadedProjects = new List<(int Id, string Name, string Identifier)>();
            int offset = 0;
            const int pageSize = 100;
            while (true)
            {
                using var projDoc = await GetRedmineJsonAsync(settings.BaseUrl, settings.ApiToken, $"projects.json?limit={pageSize}&offset={offset}", ct);
                if (!projDoc.RootElement.TryGetProperty("projects", out var projsEl)) break;

                int batchCount = 0;
                foreach (var p in projsEl.EnumerateArray())
                {
                    batchCount++;
                    loadedProjects.Add((
                        p.GetProperty("id").GetInt32(),
                        p.GetProperty("name").GetString() ?? "",
                        p.TryGetProperty("identifier", out var idf) ? (idf.GetString() ?? "") : ""
                    ));
                }

                var totalCount = projDoc.RootElement.TryGetProperty("total_count", out var tc) ? tc.GetInt32() : batchCount;
                offset += batchCount;
                if (batchCount == 0 || offset >= totalCount) break;
            }

            var existingProjs = settings.Projects.ToDictionary(p => p.RedmineProjectId);
            foreach (var p in loadedProjects)
            {
                if (existingProjs.TryGetValue(p.Id, out var cached))
                {
                    cached.Name = p.Name;
                    cached.Identifier = p.Identifier;
                }
                else
                {
                    db.RedmineProjectCaches.Add(new RedmineProjectCache
                    {
                        RedmineSettingsId = settings.Id,
                        RedmineProjectId = p.Id,
                        Name = p.Name,
                        Identifier = p.Identifier
                    });
                }
            }

            settings.LastDictionarySyncUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);

            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine", ct);
            return (rmUserId, displayName, statusCount, loadedProjects.Count);
        }

        // ==========================================
        // ИНКРЕМЕНТАЛЬНАЯ СИНХРОНИЗАЦИЯ ЗАДАЧ
        // ==========================================
        public async Task<bool> SyncDashboardIssuesAsync(int dashboardId, bool forceFull = false, CancellationToken ct = default)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var settings = await db.RedmineSettings
                .Include(s => s.Sources)
                .Include(s => s.StatusMaps)
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId, ct);

            if (settings == null || string.IsNullOrWhiteSpace(settings.BaseUrl) || string.IsNullOrWhiteSpace(settings.ApiToken))
                return false;

            var enabledSources = settings.Sources.Where(s => s.IsEnabled).ToList();
            if (!enabledSources.Any())
                return false;

            // Если ещё не знаем CurrentRedmineUserId — подтянем
            if (!settings.CurrentRedmineUserId.HasValue)
            {
                try
                {
                    using var uDoc = await GetRedmineJsonAsync(settings.BaseUrl, settings.ApiToken, "users/current.json", ct);
                    settings.CurrentRedmineUserId = uDoc.RootElement.GetProperty("user").GetProperty("id").GetInt32();
                }
                catch { }
            }

            var statusZoneMap = settings.StatusMaps.ToDictionary(m => m.RedmineStatusId, m => m.Zone);
            var dbIssues = await db.RedmineIssues
                .Where(i => i.DashboardId == dashboardId)
                .ToDictionaryAsync(i => i.RedmineIssueId, ct);

            var changedIssueIds = new HashSet<int>();
            var issueSourceMembership = dbIssues.ToDictionary(
                kv => kv.Key,
                kv => ParseSourceIds(kv.Value.MatchedSourceIdsJson)
            );

            bool anyUpdated = false;
            var now = DateTime.UtcNow;

            foreach (var source in enabledSources)
            {
                try
                {
                    var baseFilter = BuildSourceBasePath(source);
                    bool needFullReconcile = forceFull
                        || !source.LastFullReconcileUtc.HasValue
                        || (now - source.LastFullReconcileUtc.Value).TotalMinutes >= 5;

                    if (needFullReconcile)
                    {
                        // Полная сверка активного набора ID по источнику (для отлова переназначенных/исчезнувших из фильтра)
                        var currentIdsInSource = new HashSet<int>();
                        int offset = 0;
                        const int pageSize = 100;
                        DateTime? maxUpdated = source.LastMaxUpdatedOnUtc;

                        while (true)
                        {
                            var path = AppendQuery(baseFilter, $"sort=updated_on:desc&limit={pageSize}&offset={offset}");
                            using var doc = await GetRedmineJsonAsync(settings.BaseUrl, settings.ApiToken, path, ct);
                            if (!doc.RootElement.TryGetProperty("issues", out var issuesArr)) break;

                            int count = 0;
                            foreach (var el in issuesArr.EnumerateArray())
                            {
                                count++;
                                int issueId = el.GetProperty("id").GetInt32();
                                DateTime updUtc = ParseUtcDate(el.GetProperty("updated_on").GetString());
                                currentIdsInSource.Add(issueId);

                                if (!maxUpdated.HasValue || updUtc > maxUpdated.Value)
                                    maxUpdated = updUtc;

                                if (!dbIssues.TryGetValue(issueId, out var existing) || updUtc > existing.UpdatedOnUtc)
                                {
                                    changedIssueIds.Add(issueId);
                                }

                                if (!issueSourceMembership.TryGetValue(issueId, out var srcSet))
                                {
                                    srcSet = new HashSet<int>();
                                    issueSourceMembership[issueId] = srcSet;
                                }
                                srcSet.Add(source.Id);
                            }

                            var totalCount = doc.RootElement.TryGetProperty("total_count", out var tc) ? tc.GetInt32() : count;
                            offset += count;
                            if (count == 0 || offset >= totalCount || offset >= 500) break;
                        }

                        // Удаляем этот source.Id у задач, которые больше не попадают в этот фильтр
                        foreach (var kv in issueSourceMembership)
                        {
                            if (kv.Value.Contains(source.Id) && !currentIdsInSource.Contains(kv.Key))
                            {
                                kv.Value.Remove(source.Id);
                                // Нужно догрузить актуальный статус/исполнителя этой ушедшей задачи
                                changedIssueIds.Add(kv.Key);
                                anyUpdated = true;
                            }
                        }

                        source.LastMaxUpdatedOnUtc = maxUpdated;
                        source.LastFullReconcileUtc = now;
                    }
                    else
                    {
                        // Быстрый probe-запрос: 1 самая свежая задача
                        var probePath = AppendQuery(baseFilter, "sort=updated_on:desc&limit=1");
                        using var probeDoc = await GetRedmineJsonAsync(settings.BaseUrl, settings.ApiToken, probePath, ct);

                        if (probeDoc.RootElement.TryGetProperty("issues", out var probeArr) && probeArr.GetArrayLength() > 0)
                        {
                            var latestEl = probeArr[0];
                            var latestUpd = ParseUtcDate(latestEl.GetProperty("updated_on").GetString());
                            var latestId = latestEl.GetProperty("id").GetInt32();

                            bool hasNewOrUpdated = !source.LastMaxUpdatedOnUtc.HasValue
                                || latestUpd > source.LastMaxUpdatedOnUtc.Value
                                || !dbIssues.ContainsKey(latestId);

                            if (hasNewOrUpdated)
                            {
                                int offset = 0;
                                const int pageSize = 10;
                                DateTime? newestSeen = source.LastMaxUpdatedOnUtc;
                                bool reachedOld = false;

                                while (!reachedOld)
                                {
                                    var pagePath = AppendQuery(baseFilter, $"sort=updated_on:desc&limit={pageSize}&offset={offset}");
                                    using var pageDoc = await GetRedmineJsonAsync(settings.BaseUrl, settings.ApiToken, pagePath, ct);
                                    if (!pageDoc.RootElement.TryGetProperty("issues", out var pageArr)) break;

                                    int count = 0;
                                    foreach (var el in pageArr.EnumerateArray())
                                    {
                                        count++;
                                        int issueId = el.GetProperty("id").GetInt32();
                                        DateTime updUtc = ParseUtcDate(el.GetProperty("updated_on").GetString());

                                        if (!newestSeen.HasValue || updUtc > newestSeen.Value)
                                            newestSeen = updUtc;

                                        if (source.LastMaxUpdatedOnUtc.HasValue && updUtc <= source.LastMaxUpdatedOnUtc.Value && dbIssues.ContainsKey(issueId))
                                        {
                                            reachedOld = true;
                                            continue;
                                        }

                                        changedIssueIds.Add(issueId);

                                        if (!issueSourceMembership.TryGetValue(issueId, out var srcSet))
                                        {
                                            srcSet = new HashSet<int>();
                                            issueSourceMembership[issueId] = srcSet;
                                        }
                                        srcSet.Add(source.Id);
                                    }

                                    var totalCount = pageDoc.RootElement.TryGetProperty("total_count", out var tc) ? tc.GetInt32() : count;
                                    offset += count;
                                    if (count == 0 || offset >= totalCount || offset >= 100) break;
                                }

                                source.LastMaxUpdatedOnUtc = newestSeen;
                            }
                        }
                    }

                    source.LastSyncAtUtc = now;
                    source.LastError = null;
                }
                catch (Exception ex)
                {
                    source.LastSyncAtUtc = now;
                    source.LastError = ex.Message;
                    _logger.LogWarning(ex, "[Redmine] Sync error for Dash {DashId}, Source '{Name}'", dashboardId, source.Name);
                }
            }

            // Детальная догрузка ТОЛЬКО изменившихся/новых задач (даёт children, spent_hours, estimated_hours, spent_by_me)
            foreach (var issueId in changedIssueIds)
            {
                try
                {
                    var detail = await FetchIssueDetailWithMyHoursAsync(
                        settings.BaseUrl,
                        settings.ApiToken,
                        issueId,
                        settings.CurrentRedmineUserId,
                        ct);

                    if (detail == null) continue;

                    string newZone = statusZoneMap.TryGetValue(detail.StatusId, out var z) ? z : "Gray";
                    var matchedSources = issueSourceMembership.TryGetValue(issueId, out var sSet) ? sSet : new HashSet<int>();
                    bool isInActiveSource = matchedSources.Count > 0;

                    if (dbIssues.TryGetValue(issueId, out var entity))
                    {
                        bool zoneChanged = !string.Equals(entity.Zone, newZone, StringComparison.OrdinalIgnoreCase);

                        entity.Subject = detail.Subject;
                        entity.ProjectId = detail.ProjectId;
                        entity.ProjectName = detail.ProjectName;
                        entity.StatusId = detail.StatusId;
                        entity.StatusName = detail.StatusName;
                        entity.AssignedToId = detail.AssignedToId;
                        entity.AssignedToName = detail.AssignedToName;
                        entity.ParentIssueId = detail.ParentIssueId;
                        entity.HasChildren = detail.HasChildren;
                        entity.EstimatedHours = detail.EstimatedHours;
                        entity.SpentHoursTotal = detail.SpentHoursTotal;
                        entity.SpentHoursMe = detail.SpentHoursMe;
                        entity.UpdatedOnUtc = detail.UpdatedOnUtc;
                        entity.LastSyncedAtUtc = now;
                        entity.MatchedSourceIdsJson = JsonConvert.SerializeObject(matchedSources.OrderBy(x => x).ToList());
                        entity.IsInActiveSource = isInActiveSource;

                        if (zoneChanged)
                        {
                            entity.Zone = newZone;
                            entity.ZoneChangedAtUtc = now;
                            // Помечаем изменение, только если задача попала в Зелёную или Жёлтую зону
                            if (newZone == "Green" || newZone == "Yellow")
                            {
                                entity.HasUnreadZoneChange = true;
                            }
                        }
                    }
                    else
                    {
                        entity = new RedmineIssue
                        {
                            DashboardId = dashboardId,
                            RedmineIssueId = issueId,
                            Subject = detail.Subject,
                            ProjectId = detail.ProjectId,
                            ProjectName = detail.ProjectName,
                            StatusId = detail.StatusId,
                            StatusName = detail.StatusName,
                            Zone = newZone,
                            AssignedToId = detail.AssignedToId,
                            AssignedToName = detail.AssignedToName,
                            ParentIssueId = detail.ParentIssueId,
                            HasChildren = detail.HasChildren,
                            EstimatedHours = detail.EstimatedHours,
                            SpentHoursTotal = detail.SpentHoursTotal,
                            SpentHoursMe = detail.SpentHoursMe,
                            UpdatedOnUtc = detail.UpdatedOnUtc,
                            ZoneChangedAtUtc = now,
                            HasUnreadZoneChange = (newZone == "Green" || newZone == "Yellow"),
                            FirstSeenAtUtc = now,
                            LastSyncedAtUtc = now,
                            MatchedSourceIdsJson = JsonConvert.SerializeObject(matchedSources.OrderBy(x => x).ToList()),
                            IsInActiveSource = isInActiveSource
                        };
                        db.RedmineIssues.Add(entity);
                        dbIssues[issueId] = entity;
                    }

                    anyUpdated = true;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "[Redmine] Failed fetching detail for issue #{IssueId}", issueId);
                }
            }

            // Обновляем membership в базе даже если сама задача не менялась, но вылетела из источника
            foreach (var kv in dbIssues)
            {
                if (issueSourceMembership.TryGetValue(kv.Key, out var srcSet))
                {
                    var serialized = JsonConvert.SerializeObject(srcSet.OrderBy(x => x).ToList());
                    if (kv.Value.MatchedSourceIdsJson != serialized)
                    {
                        kv.Value.MatchedSourceIdsJson = serialized;
                        kv.Value.IsInActiveSource = srcSet.Count > 0;
                        anyUpdated = true;
                    }
                }
            }

            await db.SaveChangesAsync(ct);

            if (anyUpdated)
            {
                await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine", ct);
            }

            return anyUpdated;
        }

        private async Task<FetchedIssueDetail?> FetchIssueDetailWithMyHoursAsync(
            string baseUrl, string apiToken, int issueId, int? currentUserId, CancellationToken ct)
        {
            using var doc = await GetRedmineJsonAsync(baseUrl, apiToken, $"issues/{issueId}.json?include=children", ct);
            if (!doc.RootElement.TryGetProperty("issue", out var issue))
                return null;

            var detail = new FetchedIssueDetail
            {
                Subject = issue.GetProperty("subject").GetString() ?? $"#{issueId}",
                ProjectId = issue.GetProperty("project").GetProperty("id").GetInt32(),
                ProjectName = issue.GetProperty("project").GetProperty("name").GetString() ?? "",
                StatusId = issue.GetProperty("status").GetProperty("id").GetInt32(),
                StatusName = issue.GetProperty("status").GetProperty("name").GetString() ?? "",
                UpdatedOnUtc = ParseUtcDate(issue.GetProperty("updated_on").GetString())
            };

            if (issue.TryGetProperty("assigned_to", out var assignee) && assignee.ValueKind == JsonValueKind.Object)
            {
                detail.AssignedToId = assignee.GetProperty("id").GetInt32();
                detail.AssignedToName = assignee.GetProperty("name").GetString();
            }

            if (issue.TryGetProperty("parent", out var parent) && parent.ValueKind == JsonValueKind.Object)
            {
                detail.ParentIssueId = parent.GetProperty("id").GetInt32();
            }

            if (issue.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            {
                detail.HasChildren = children.GetArrayLength() > 0;
            }

            if (issue.TryGetProperty("estimated_hours", out var est) && est.ValueKind == JsonValueKind.Number)
            {
                detail.EstimatedHours = est.GetDouble();
            }

            if (issue.TryGetProperty("spent_hours", out var sp) && sp.ValueKind == JsonValueKind.Number)
            {
                detail.SpentHoursTotal = sp.GetDouble();
            }

            // Личные списания (user_id=me) с пагинацией
            double myHours = 0;
            int offset = 0;
            const int limit = 100;
            while (true)
            {
                using var teDoc = await GetRedmineJsonAsync(
                    baseUrl,
                    apiToken,
                    $"time_entries.json?issue_id={issueId}&user_id=me&limit={limit}&offset={offset}",
                    ct);

                if (!teDoc.RootElement.TryGetProperty("time_entries", out var entries)) break;

                int count = 0;
                foreach (var entry in entries.EnumerateArray())
                {
                    count++;
                    if (entry.TryGetProperty("hours", out var h) && h.ValueKind == JsonValueKind.Number)
                    {
                        myHours += h.GetDouble();
                    }
                }

                var totalCount = teDoc.RootElement.TryGetProperty("total_count", out var tc) ? tc.GetInt32() : count;
                offset += count;
                if (count == 0 || offset >= totalCount) break;
            }

            detail.SpentHoursMe = Math.Round(myHours, 2);
            return detail;
        }

        // ==========================================
        // КОНТРОЛЬ ИСПОЛНЕНИЯ И АВТОСПИСАНИЕ В ЛОКАЛЬНЫЙ ТРЕКЕР
        // ==========================================
        public async Task<RedmineActiveSessionViewDto> StartTaskAsync(int dashboardId, int userId, int redmineIssueId, int? tzOffsetMin = null)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var issue = await db.RedmineIssues
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.DashboardId == dashboardId && i.RedmineIssueId == redmineIssueId);

            if (issue == null)
                throw new KeyNotFoundException($"Redmine issue #{redmineIssueId} not found in local cache.");

            var settings = await db.RedmineSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId);

            int effectiveTzOffset = tzOffsetMin ?? settings?.TimezoneOffsetMin ?? 0;

            var session = await db.RedmineActiveSessions
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId && s.UserId == userId);

            var nowUtc = DateTime.UtcNow;

            if (session == null)
            {
                session = new RedmineActiveSession
                {
                    DashboardId = dashboardId,
                    UserId = userId
                };
                db.RedmineActiveSessions.Add(session);
            }
            else if (session.RedmineIssueId.HasValue && session.StartedAtUtc.HasValue)
            {
                // Если нажали на уже активную задачу — ничего не делаем
                if (session.RedmineIssueId.Value == redmineIssueId)
                {
                    return ToSessionViewDto(session);
                }

                // Закрываем предыдущую задачу и пишем в локальный трекер (если >= 1 мин)
                await LogSessionToTimeTrackerAsync(
                    db,
                    userId,
                    session.RedmineIssueId.Value,
                    session.StartedAtUtc.Value,
                    nowUtc,
                    session.TimezoneOffsetMin);
            }

            session.RedmineIssueId = issue.RedmineIssueId;
            session.IssueSubject = issue.Subject;
            session.StartedAtUtc = nowUtc;
            session.TimezoneOffsetMin = effectiveTzOffset;
            session.PausedByBreakIssueId = null;
            session.PausedByBreakSubject = null;

            await db.SaveChangesAsync();
            await BroadcastExecutionUpdatesAsync(dashboardId);

            return ToSessionViewDto(session);
        }

        public async Task<RedmineActiveSessionViewDto> StopTaskAsync(int dashboardId, int userId, int? tzOffsetMin = null)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var session = await db.RedmineActiveSessions
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId && s.UserId == userId);

            if (session == null)
                return new RedmineActiveSessionViewDto(null, null, null, null, null);

            var nowUtc = DateTime.UtcNow;
            if (session.RedmineIssueId.HasValue && session.StartedAtUtc.HasValue)
            {
                await LogSessionToTimeTrackerAsync(
                    db,
                    userId,
                    session.RedmineIssueId.Value,
                    session.StartedAtUtc.Value,
                    nowUtc,
                    tzOffsetMin ?? session.TimezoneOffsetMin);
            }

            session.RedmineIssueId = null;
            session.IssueSubject = null;
            session.StartedAtUtc = null;
            session.PausedByBreakIssueId = null;
            session.PausedByBreakSubject = null;

            await db.SaveChangesAsync();
            await BroadcastExecutionUpdatesAsync(dashboardId);

            return ToSessionViewDto(session);
        }

        public async Task HandleBreakTransitionAsync(int dashboardId, int userId, bool enteringBreak, int? tzOffsetMin = null)
        {
            if (userId <= 0) return;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var session = await db.RedmineActiveSessions
                .FirstOrDefaultAsync(s => s.DashboardId == dashboardId && s.UserId == userId);

            if (session == null) return;

            var nowUtc = DateTime.UtcNow;
            bool changed = false;

            if (enteringBreak)
            {
                // Ушли на обед -> останавливаем текущую задачу, списываем время и запоминаем её
                if (session.RedmineIssueId.HasValue && session.StartedAtUtc.HasValue)
                {
                    await LogSessionToTimeTrackerAsync(
                        db,
                        userId,
                        session.RedmineIssueId.Value,
                        session.StartedAtUtc.Value,
                        nowUtc,
                        tzOffsetMin ?? session.TimezoneOffsetMin);

                    session.PausedByBreakIssueId = session.RedmineIssueId;
                    session.PausedByBreakSubject = session.IssueSubject;
                    session.RedmineIssueId = null;
                    session.IssueSubject = null;
                    session.StartedAtUtc = null;
                    changed = true;
                }
            }
            else
            {
                // Вернулись с обеда -> возобновляем запомненную задачу с новым StartAtUtc
                if (!session.RedmineIssueId.HasValue && session.PausedByBreakIssueId.HasValue)
                {
                    session.RedmineIssueId = session.PausedByBreakIssueId;
                    session.IssueSubject = session.PausedByBreakSubject;
                    session.StartedAtUtc = nowUtc;
                    if (tzOffsetMin.HasValue)
                        session.TimezoneOffsetMin = tzOffsetMin.Value;
                    session.PausedByBreakIssueId = null;
                    session.PausedByBreakSubject = null;
                    changed = true;
                }
            }

            if (changed)
            {
                await db.SaveChangesAsync();
                await BroadcastExecutionUpdatesAsync(dashboardId);
            }
        }

        private async Task LogSessionToTimeTrackerAsync(
            AppDbContext db,
            int userId,
            int redmineIssueId,
            DateTime startedAtUtc,
            DateTime endedAtUtc,
            int tzOffsetMinutes)
        {
            var elapsed = endedAtUtc - startedAtUtc;
            int totalMinutes = (int)Math.Floor(elapsed.TotalMinutes);

            // Меньше 1 минуты — не учитываем (защита от мискликов)
            if (totalMinutes < 1)
                return;

            // JS getTimezoneOffset() возвращает (UTC - Local) в минутах, напр. -180 для UTC+3
            var startLocal = startedAtUtc.AddMinutes(-tzOffsetMinutes);
            var endLocal = endedAtUtc.AddMinutes(-tzOffsetMinutes);

            // Имя строго: #номер (время)
            var taskName = $"#{redmineIssueId} ({startLocal:HH:mm}-{endLocal:HH:mm})";
            var issueTagStr = redmineIssueId.ToString();

            // Ищем или создаём теги: "auto" и "<номер>" (UI сам префиксирует #)
            var allTags = await db.Tags.ToListAsync();
            var autoTag = allTags.FirstOrDefault(t => t.Name.Equals("auto", StringComparison.OrdinalIgnoreCase));
            if (autoTag == null)
            {
                autoTag = new Tag { Name = "auto" };
                db.Tags.Add(autoTag);
                allTags.Add(autoTag);
            }

            var issueTag = allTags.FirstOrDefault(t => t.Name.Equals(issueTagStr, StringComparison.OrdinalIgnoreCase));
            if (issueTag == null)
            {
                issueTag = new Tag { Name = issueTagStr };
                db.Tags.Add(issueTag);
                allTags.Add(issueTag);
            }

            var task = new TaskItem
            {
                UserId = userId,
                Name = taskName,
                RedmineIssueId = redmineIssueId,
                Tags = new List<Tag> { autoTag, issueTag }
            };
            db.Tasks.Add(task);

            var entry = new TimeEntry
            {
                TaskItem = task,
                Date = DateTime.SpecifyKind(startLocal.Date, DateTimeKind.Unspecified),
                DurationMinutes = totalMinutes
            };
            db.TimeEntries.Add(entry);
        }

        private async Task BroadcastExecutionUpdatesAsync(int dashboardId)
        {
            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "redmine");
            await _hub.Clients.Group(dashboardId.ToString()).SendAsync("InvalidateData", "timetracking");
        }

        // ==========================================
        // HELPERS
        // ==========================================
        private static RedmineActiveSessionViewDto ToSessionViewDto(RedmineActiveSession s) =>
            new(s.RedmineIssueId, s.IssueSubject, s.StartedAtUtc, s.PausedByBreakIssueId, s.PausedByBreakSubject);

        private static string BuildSourceBasePath(RedmineSource src)
        {
            var proj = src.ProjectIdentifier?.Trim();
            var prefix = string.IsNullOrEmpty(proj) ? "issues.json" : $"projects/{Uri.EscapeDataString(proj)}/issues.json";
            var q = (src.QueryParams ?? "").Trim().TrimStart('?');
            return string.IsNullOrEmpty(q) ? prefix : $"{prefix}?{q}";
        }

        private static string AppendQuery(string path, string extraParams)
        {
            if (string.IsNullOrWhiteSpace(extraParams)) return path;
            return path.Contains('?') ? $"{path}&{extraParams}" : $"{path}?{extraParams}";
        }

        private static DateTime ParseUtcDate(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return DateTime.UtcNow;
            if (DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto))
                return dto.UtcDateTime;
            return DateTime.UtcNow;
        }

        public static List<int> ParseSourceIdsList(string? json)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<int>();
            try { return JsonConvert.DeserializeObject<List<int>>(json) ?? new List<int>(); }
            catch { return new List<int>(); }
        }

        private static HashSet<int> ParseSourceIds(string? json) => new(ParseSourceIdsList(json));

        private class FetchedIssueDetail
        {
            public string Subject { get; set; } = "";
            public int ProjectId { get; set; }
            public string ProjectName { get; set; } = "";
            public int StatusId { get; set; }
            public string StatusName { get; set; } = "";
            public int? AssignedToId { get; set; }
            public string? AssignedToName { get; set; }
            public int? ParentIssueId { get; set; }
            public bool HasChildren { get; set; }
            public double? EstimatedHours { get; set; }
            public double SpentHoursTotal { get; set; }
            public double SpentHoursMe { get; set; }
            public DateTime UpdatedOnUtc { get; set; }
        }
    }
}