# Dashboard Project — Справочник архитектуры (для разработчиков и AI-агентов)

Личный/командный self-hosted дашборд в стиле киберпанк-терминала (заметки, чеклисты, ссылки, календари, напоминания, uptime-мониторинг, трекер времени, статусы команды, почта IMAP/POP3, Telegram-сводка, погода, курсы валют/крипты, AI-подкаст на Gemini + TTS, лист персонажа и каталог D&D 5e).

---

## 1. Структура репозитория и стек

| Часть | Папка | Стек |
|---|---|---|
| **Backend** | `DashboardApi/` | ASP.NET Core Web API (.NET 8), EF Core 8.0.22 + **SQLite**, SignalR, NLog |
| **Node-мост (Telegram)** | `DashboardApi/NodeScripts/telegram.js` | `Jering.Javascript.NodeJS` + GramJS (`telegram`, `StringSession`, `Api`) |
| **Frontend** | `DashboardFront/` | **Vue 3** (`<script setup>`), Vue Router 4, Vite, Tailwind CSS, `@microsoft/signalr`, `vue-codemirror` (JSON, SQL/SQLite) |

**Ключевые пакеты бэкенда:** `BCrypt.Net-Next`, `Newtonsoft.Json` (наряду с `System.Text.Json`), `MailKit`/`MimeKit`, `Ical.Net`, `GenerativeAI` (Gemini SDK), `Swashbuckle` (Swagger только в Development), `JwtBearer`, `OpenIdConnect`.

**Dev-прокси (`DashboardFront/vite.config.js`):**
- `/api` → `https://localhost:7052` (`secure: false`, `ws: true` для SignalR)
- `/geo-proxy` → `https://api.ip.sb/geoip` (в текущем `NetworkWidget.vue` не используется)
- CORS на бэкенде разрешён для `http://localhost:5173` с `AllowCredentials()`.

---

## 2. Запуск, конфигурация и БД при старте (`Program.cs`)

### Переменные конфигурации (`appsettings.json` / env)
- `ConnectionStrings:DefaultConnection` (по умолчанию `Data Source=dashboard.db`)
- `Jwt:Key`, `Jwt:Issuer`, `Jwt:Audience` *(если не заданы — используются захардкоженные дефолты!)*
- `Authentik:Authority`, `Authentik:ClientId`, `Authentik:ClientSecret`, `Authentik:CallbackPath` (по умолчанию `/api/auth/signin-authentik`). OIDC включается **только** если заданы `Authority` и `ClientId`.
- `Gemini:ApiKey`, `Gemini:ModelName` (по умолчанию `gemini-1.5-flash`), `Gemini:SystemInstruction`
- `Tts:VoiceName` (по умолчанию `ru-RU-DmitryNeural`), `Tts:Speed` (`+0%`), `Tts:Pitch` (`+0Hz`)

### Автомиграции и сидинг
- При старте создаётся копия `dashboard.db.bak`, накатываются pending-миграции (`db.Database.Migrate()`), при успехе `.bak` удаляется, при ошибке — восстанавливается и выполняется `Environment.Exit(1)`.
- Если таблица `Users` пустая — создаётся админ `admin` / `123` (`IsAdmin = true`).
- `UseForwardedHeaders()` включён для `X-Forwarded-For/Proto/Host` (`KnownNetworks`/`KnownProxies` очищены).
- Раздаётся статика из `wwwroot` + `MapFallbackToFile("index.html")`.

### Время жизни сервисов (DI)
- **Singleton:** `TelegramService`
- **Scoped:** `AuthService`, `MorningReportService`, `EdgeTtsService`, `GeminiPodcastService`, `WeatherService`, `CalendarAggregatorService`, `EmailService`
- **Hosted (`BackgroundService`):**
  - `ReminderBackgroundService` — каждые 10 сек шлёт `ReceiveReminder` в группу дашборда (с дедупликацией по `(id, targetTime)` в `ConcurrentDictionary`).
  - `MonitoringBackgroundService` — каждую 1 мин проверяет активные мониторы (`Ping` / `Http`), у которых истёк `IntervalMin`, шлёт `InvalidateData("monitoring")`.
  - `SmartPollerService` — каждые 30 сек опрашивает все интеграции `Telegram` и `Email`, сравнивает сериализованный JSON с кэшем и при изменении шлёт `InvalidateData("telegram" | "email")`.

---

## 3. Авторизация, роли и права доступа

### Схемы аутентификации
1. **JWT Bearer** (схема по умолчанию, срок жизни токена 7 дней).
   - Claims: `sub` (`Username`), `id` (`User.Id`), `isAdmin` (`"true"`/`"false"`).
   - Для SignalR токен передаётся в query-параметре `?access_token=...` на путях `/api/hub*`.
2. **Authentik OIDC** (опционально, Code + PKCE, `MapInboundClaims = false`, `GetClaimsFromUserInfoEndpoint = true`):
   - Использует временную cookie-схему `ExternalCookie` (`Dashboard.ExternalAuth`, 10 мин).
   - **Логин:** `/api/auth/authentik/login` → `/callback` → строгий поиск по неизменному `sub` (без авто-слияния по email/username) → при отсутствии создаёт нового пользователя с пустым `PasswordHash` + `MAIN_DASHBOARD` → одноразовый `sso_code` на 60 сек в `IMemoryCache` → фронт меняет его на JWT через `POST /api/auth/sso-exchange`.
   - **Привязка в профиле:** `link-init` (выдаёт ticket на 3 мин) → `link-start` → `link-callback` → `DELETE /api/auth/authentik/link` (запрещено, если у юзера пустой `PasswordHash`).
   - **Привязка админом:** `/api/admin/users/{id}/authentik-link` с опцией `ForceTransfer`.

### Матрица прав на дашборд
- **Owner:** `dashboard.UserId == userId` — полный доступ (настройки, удаление дашборда, команда, календари, ручные события, конфиги интеграций).
- **Editor:** запись в `DashboardAccesses` с `Role = "Editor"` — изменение контента (ссылки, заметки, статус смены/обеда, напоминания, мониторы, watchlist статусов команды, отметка прочитанных POP3).
- **Viewer:** запись в `DashboardAccesses` с `Role = "Viewer"` — только чтение приватного дашборда.
- **Anonymous (`IsPublic = true`):** чтение публичного дашборда, заметок, событий, статуса, мониторов (+ `force-check`), напоминаний (GET), погоды, конфигов crypto/fiat, сообщений Telegram/Email, батч-статусов команды (при переданном публичном `dashboardId`).
  - **Особенность D&D:** при `IsPublic == true` в `DndController` **анонимам разрешён и `PUT`** на лист персонажа и общий каталог владельца.
- **Admin:** claim `isAdmin == "true"` — доступ к `/api/admin/*`, включая произвольный SQL-консоль к SQLite.

---

## 4. Схема базы данных (`DashboardApi/Data/AppDbContext.cs`)

Последняя миграция в репозитории: `20261212185326_v3_authentik_sso`.

### Основные таблицы
- `Users` (`Id`, `Username`, `Email`, `PasswordHash`, `IsAdmin`, `StatusText`, `StatusEmoji`, `StatusMessage`, `StatusColor`, `LastStatusUpdate`)
- `UserExternalLogins` (`Id`, `UserId`, `LoginProvider`, `ProviderKey`, `CreatedAtUtc`) — unique `(LoginProvider, ProviderKey)` и `(UserId, LoginProvider)`
- `Dashboards` (`Id`, `Title`, `IsPublic`, `ScheduleEnabled`, `ScheduleStart`, `ScheduleEnd`, `ScheduleDays` `"1,2,3,4,5"`, `WidgetLayout` JSON, `HeaderLayout` JSON, `UserId`, `UrgencyCriticalMin`, `UrgencyWarningMin`)
- `DashboardAccesses` (`Id`, `DashboardId`, `UserId`, `Role`)
- `Statuses` (`DashboardStatus`: 1:1 unique `DashboardId`, `IsBreak`, `BreakStartTs`, `TotalBreakMs`, `LastUpdate`)
- `Categories` → `Items` (`Name`, `Url`, `UrlLocal`, `Description`, `Icon`)
- `Calendars` (`Name`, `Url`, `Icon`, `DaysAhead` — `0` значит 365 дней)
- `ManualEvents` (`Name`, `Date`, `Icon`)
- `Notes` (`Title`, `Content`, `IsArchived`, `IsPinned`, `Order`, `Type` `"Text"`/`"Checklist"`, `PublicId` Guid?)
  - Порядок сортировки: `IsPinned DESC` → `Order ASC` → `Id DESC`. Новая незакреплённая заметка получает `minOrder - 1`.
- `Reminders` (`Message`, `TargetTime` UTC, `RecurrenceType` `"None"`/`"Daily"`/`"Interval"`, `RecurrenceIntervalMin`)
- `Monitors` (`Name`, `Type` `"Ping"`/`"Http"`, `Target`, `IntervalMin` min 10, `IsActive`, `IsUp`, `LastCheck`, `ResponseTimeMs`, `LastError`)
- `Pop3SeenMessages` (`DashboardId`, `MessageUid`, `SeenAtUtc`) — unique `(DashboardId, MessageUid)`
- `Tags` (unique `Name`) ↔ `Tasks` (`UserId`, `Name`) → `TimeEntries` (`Date`, `DurationMinutes`)
- `DndCharacters` (`DashboardId`, `DataJson`) — JSON-документ листа персонажа
- `DndCatalogs` (`UserId`, `DataJson`) — JSON-документ общего каталога предметов/заклинаний пользователя
- `ReportSnapshots` (`UserId`, `DashboardId?`, `CreatedAt`, `NotesJson`, `LinksJson`) — снимки для diff в утреннем отчёте
- `ReportStates` — **неиспользуемая легаси-таблица** (кандидат на удаление)

### Полиморфная таблица `Integrations` (главный техдолг, в плане на нормализацию)
`Id`, `Type`, `ConfigJson`, `SessionData` (мёртвый `byte[]?`, всегда обнуляется), `DashboardId`.
В `ConfigJson` сейчас хранятся 7 разных типов:
1. `"Email"` — `EmailConfigDto` (IMAP/POP3, host/port, SSL/StartTLS, creds, regex-фильтры, `LinkTemplate`, `Pop3FetchLimit`, `Pop3SeenRetentionDays`)
2. `"Telegram"` — `TelegramConfigData` (`Session`, `Active`, `Aliases[]` с `OriginalName`/`AliasName`/`HideText`)
3. `"Weather"` — `WeatherConfigDto` (`Latitude`, `Longitude`, `CityName`)
4. `"Crypto"` — `CryptoConfigDto` (`Coins[]` CoinGecko IDs)
5. `"Fiat"` — `FiatConfigDto` (`BaseCurrency`, `Targets[]`, `UseInverse`)
6. `"WebScraper"` — `WebScraperConfigDto` (`InterestsPrompt`, `Targets[]` HTML/RSS)
7. `"UserStatus"` — `UserStatusConfigDto` (`ExtraUsers[]` usernames)

---

## 5. Карта API эндпоинтов

- **`/api/auth`** (`AuthController`): `GET providers`, `POST login`, `POST register`, `POST reset-password`, `GET authentik/login`, `GET authentik/callback`, `POST sso-exchange`, `GET authentik/status`, `POST authentik/link-init`, `GET authentik/link-start`, `GET authentik/link-callback`, `DELETE authentik/link`
- **`/api/admin`** (`AdminController`, только admin): `GET users`, `POST users/{id}/authentik-link`, `DELETE users/{id}/authentik-link`, `POST users/{id}/reset-password`, `DELETE users/{id}`, `POST sql`, `GET schema`
- **`/api/dashboards`** (`DashboardController`): `GET {id}`, `GET list`, `POST /`, `PATCH {id}`, `DELETE {id}`, `GET/POST {id}/access`, `DELETE {id}/access/{userId}`, а также корневые: `GET /api/whoami`, `GET/POST /api/status/{dashboardId}`
- **`/api/dashboards/{dashboardId}/resources`** (`ResourcesControllers.cs`, класс `ResourcesController`, Owner): `PUT calendars`, `PUT manual-events` (оба — wipe & replace)
- **`/api/content`** (`ContentController`): `PUT {dashboardId}/structure` (wipe & replace категорий/ссылок), `GET {dashboardId}/notes`, `GET {dashboardId}/notes/archive`, `PUT {dashboardId}/notes`, `POST/DELETE {dashboardId}/notes/{noteId}/share`, `POST .../archive`, `POST .../restore`, `DELETE .../{noteId}`
- **`/api/notes`** (`NotesController`, **основной API заметок на фронте**): `GET archive/{dashboardId}`, `POST /`, `PUT reorder`, `PATCH {id}`, `DELETE {id}`
- **`/api/public`** (`PublicController`): `GET notes/{guid}`
- **`/api/events`** (`EventsController`): `GET {id}` (макс. 200 событий, ручные + iCal)
- **`/api/integrations`** (`IntegrationsController`):
  - `{id}/telegram/{login-start, login-complete, settings, messages}`
  - `{id}/crypto/settings`
  - `{id}/fiat/settings`
  - `{id}/email/{settings, client-info, messages, seen}`
  - `{id}/webscraper/settings`
- **`/api/weather`** (`WeatherController`): `GET search?q=`, `PUT dashboards/{id}/settings`, `GET dashboards/{id}`, `GET dashboards/{id}/settings`
- **`/api/monitoring`** (`MonitoringController`): `GET/POST {dashboardId}`, `PATCH/DELETE {id}`, `POST {dashboardId}/toggle-all?active=`, `POST {dashboardId}/force-check`
- **`/api/reminders`** (`RemindersController`): `GET/POST {dashboardId}`, `POST {id}/ack`, `DELETE {id}`
- **`/api/time`** (`TimeTrackingController`): `POST log`, `GET daily-summary?date=`, `DELETE entries/{id}`, `GET/DELETE tags`, `POST/DELETE tasks/{taskId}/tags/{tagId?}`, `POST import`
- **`/api/users/status`** (`UserStatusController`): `GET/PUT me`, `POST batch?dashboardId=`, `GET/POST settings/{dashboardId}`
- **`/api/reports`** (`ReportController`): `GET morning` (`saveSnapshot=false`), `GET podcast` (`saveSnapshot=false`), `GET podcast/audio` (`saveSnapshot=true`), `GET test-tts`
- **`/api/dnd`** (`DndController`): `GET/PUT {dashboardId}/character`, `GET/PUT catalog?dashboardId=`

---

## 6. Real-time (SignalR)

- Хаб: `DashboardApi/Hubs/NotificationHub.cs`, маршрут `/api/hub/notifications`.
- Клиент при входе вызывает `JoinDashboard(dashboardId.toString())`.
- События сервер → клиент:
  - `InvalidateData(target)` — допустимые `target`: `content`, `layout`, `notes`, `calendar`, `monitoring`, `telegram`, `email`, `userstatus`, `dnd_character`, `dnd_catalog`.
  - `ReceiveReminder({ id, message, isRecurring })` — в `useSignalR.js` маппится на внутреннее событие `'alarm'`.
- При переподключении `useSignalR.js` повторно джойнится в группу, вызывает `flushOutbox()`, затем тихо обновляет данные (`reconnect_dashboard` + таргеты виджетов, **без** `'alarm'`).

---

## 7. Архитектура фронтенда (`DashboardFront/src/`)

### Маршруты (`router/index.js`)
- `/login`, `/register`
- `/` → редирект на первый доступный дашборд; если список пуст при валидном токене — автосоздаёт `MAIN_DASHBOARD`
- `/:dashboardId(\d+)` → `DashboardView.vue`
- `/note/:guid` → `PublicNoteView.vue`
- `/admin` → `AdminView.vue` (проверка `localStorage.is_admin === 'true'`)

### Ключевые модули
- `api.js` — обёртка над `fetch('/api...')`. Подставляет `Authorization: Bearer`, детектит падение бэкенда/прокси (`TypeError`, `502/503/504`, не-JSON `500`), при `401` чистит `jwt_token` и редиректит на `/login` (если не передан `skipAuthRedirect: true`).
- `composables/useSignalR.js` — единое singleton-соединение с автореконнектом `[0, 2s, 5s, 10s, 30s]`.
- `composables/useOfflineSync.js` — персистентная оффлайн-очередь операций (`localStorage: dash_outbox_v1`) + кэши (`dash_cache_*`). Поддерживает `note_create/update/delete/reorder`, `reminder_create/ack/delete`, `time_log/delete/tag_add/tag_remove`. При создании в оффлайне используются отрицательные `tempId = -Date.now()`, которые при синке заменяются на серверные ID. Конфликт по `content` заметки определяется по `baseServerContent` (побеждает сервер через `note_conflict_pulled`). Проигрывает звуки при потере/восстановлении связи.
- `config/widgets.js` — реестр всех **15 виджетов** (`weather`, `telegram`, `events`, `email`, `crypto`, `hackernews`, `calculator`, `fiat`, `reminders`, `monitoring`, `userstatus`, `timetracking`, `podcast`, `dndsheet`, `dndcatalog`) с хоткеями `Alt+<keyChar>` (`W, T, E, M, B, N, C, F, R, U, P, K, O, D, G`) для плавающих окон.
- **`TimeStatusWidget.vue`** — часы, прогресс смены, таймер обеда с автосбросом в 00:00, автоматически синхронизирует статус команды через `PUT /users/status/me` (`На обеде` / `Вернулся`).
- **Внешние API, вызываемые напрямую из браузера (без прокси):**
  - CoinGecko (`CryptoWidget` / `CryptoSettingsModal`)
  - `@fawazahmed0/currency-api` на jsDelivr (`FiatWidget` / `FiatSettingsModal`)
  - Hacker News Firebase API (`HackerNewsWidget`)
  - `api.ipify.org` и `geoip.detector404.ru` (`NetworkWidget`)

### Ключи `localStorage`
`jwt_token`, `username`, `is_admin`, `reminders_overlay`, `dash_outbox_v1`, `dash_cache_*`.

---

## 8. Важные особенности, грабли и известный техдолг

1. **Опечатки в именах папок/файлов (не переименовывать без глобального рефакторинга):**
   - `DashboardFront/src/components/Wigets/` (без буквы `d`!)
   - `DashboardApi/Controllers/ResourcesControllers.cs` (класс `ResourcesController`)
   - `DashboardApi/DTOs/Nodes/NoteDto.cs`, `DTOs/Emails/`, `DTOs/Weathers/`
2. **Смешение сериализаторов JSON (`Newtonsoft.Json` vs `System.Text.Json`):**
   - Контроллеры, отдающие `Content(integration.ConfigJson, "application/json")`, возвращают **PascalCase** (`CityName`, `Targets`, `ExtraUsers`), из-за чего на фронте есть костыли `settings.CityName`, `t.Name ?? t.name`, `extraUsers || ExtraUsers`.
3. **SQLite и кириллица:** `ToLower()` в SQLite не работает для кириллицы, поэтому `TimeTrackingController` грузит `Tasks`/`Tags` в память и сравнивает через `StringComparison.OrdinalIgnoreCase`.
4. **Дублирование API заметок:** и `NotesController`, и `ContentController` содержат эндпоинты заметок. Живой фронт пишет через `/api/notes`, читает список через `/api/content/{id}/notes`.
5. **POP3 + StartTLS (актуальное состояние):**
   - Добавлен флаг `UseStartTls` (в `EmailConfigDto`, `EmailService.FetchPop3Async`, `IntegrationsController`, `EmailSettingsModal.vue`).
   - Серверы вроде `pop.aisgorod.ru` анонсируют APOP-баннер и рвут сокет после первой неудачной попытки авторизации: требуется **логин без `@домен`**, `client.Capabilities &= ~Pop3Capabilities.Apop;` и `client.AuthenticationMechanisms.Clear();` (режим `USER`/`PASS` поверх StartTLS).
6. **Telegram Node.js (`NodeScripts/telegram.js`):**
   - В коде захардкожены `apiId`/`apiHash`. При двух параллельных клиентах с одной сессией возникает `406: AUTH_KEY_DUPLICATED`.
   - Маскирование названий чатов/текста (`Aliases`) применяется на сервере в `TelegramService`; кэш `RecentChats` хранится только в RAM.
7. **Мелкие известные баги:**
   - В `DndCatalogWidget.vue` в шаблоне осталось `editingItemIndex !== idx` / `editingSpellIndex !== idx` вместо сравнения объектов `editingItem !== item` / `editingSpell !== spell`.
   - В `SettingsModal.vue` виджет `dndcatalog` есть в `widgetRegistry` (для хедера), но отсутствует в `defaultWidgets` (сайдбар).
   - В `router/index.js` при автосоздании дашборда строка `await createRes.ok ? await createRes.json() : null`.
   - `DashboardView.vue` при `logout` чистит только `jwt_token` (не удаляет `username` и `is_admin`).
   - EF Core пишет `MultipleCollectionIncludeWarning` в `DashboardController.GetDashboardView` и `MorningReportService.GenerateReportAsync` (нет `.AsSplitQuery()`).
8. **Безопасность (осознавать при доработках):**
   - `POST /api/auth/reset-password` доступен без авторизации и сбрасывает пароль любому юзеру, выводя новый пароль в лог.
   - В `Program.cs` есть дефолтный `Jwt:Key` и сид `admin`/`123`.
   - `MonitoringController.ForceCheck` помечен `[AllowAnonymous]` (гости на публичном дашборде могут дергать Ping/HTTP).
   - `EmailConfig.Password` и `Telegram.Session` хранятся в БД открытым текстом.
9. **Ближайший архитектурный план — нормализация `Integrations`:**
   - Заменить полиморфную таблицу `Integrations` на 10 типизированных таблиц (`EmailSettings`, `TelegramSettings`, `TelegramChatAliases`, `WeatherSettings`, `CryptoWatchlistItems`, `FiatSettings`, `FiatTargetCurrencies`, `WebScraperSettings`, `WebScraperTargets`, `UserStatusWatchlistItems` с FK на `Users.Id`), удалить `ReportStates`, добавить недостающие unique-индексы (`DashboardAccesses`, `DndCharacters`, `DndCatalogs`, `Users.Username`).
   - Миграцию проводить в два этапа: **Extend + C# backfill → Switch → Verify → Drop `Integrations`**.

---

## 9. Конвенции для внесения изменений

- При добавлении/изменении **виджета** обязательно проверить: `DashboardFront/src/config/widgets.js`, `defaultWidgets` в `SettingsModal.vue`, папку `src/components/Wigets/<Name>/`, и при необходимости `MorningReportService.cs`.
- При изменении **схемы БД** всегда создавать EF-миграцию и учитывать, что `Program.cs` применяет её автоматически при старте (SQLite-ограничения учитывать заранее).
- Любой новый **мутирующий запрос** для заметок/напоминаний/тайм-трекера желательно проводить через `useOfflineSync` (`enqueueOperation` + обработчик в `flushOutbox`) и при необходимости слать `InvalidateData` через SignalR.
- Не возвращать из API сырой `Content(json, "application/json")` — возвращать типизированные DTO (чтобы везде был единый `camelCase`).
- Не логировать пароли, JWT, `AUTH PLAIN` или `Telegram.Session`.