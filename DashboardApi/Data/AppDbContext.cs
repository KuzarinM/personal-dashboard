using DashboardApi.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace DashboardApi.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<User> Users { get; set; }
        public DbSet<Dashboard> Dashboards { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<Item> Items { get; set; }
        public DbSet<CalendarSource> Calendars { get; set; }
        public DbSet<ManualEvent> ManualEvents { get; set; }
        public DbSet<Note> Notes { get; set; }
        public DbSet<DashboardStatus> Statuses { get; set; }
        public DbSet<Reminder> Reminders { get; set; }
        public DbSet<DashboardAccess> DashboardAccesses { get; set; }
        public DbSet<Integration> Integrations { get; set; }
        public DbSet<MonitorItem> Monitors { get; set; }
        public DbSet<Tag> Tags { get; set; }
        public DbSet<TaskItem> Tasks { get; set; }
        public DbSet<TimeEntry> TimeEntries { get; set; }
        public DbSet<ReportState> ReportStates { get; set; }
        public DbSet<ReportSnapshot> ReportSnapshots { get; set; }
        public DbSet<DndCharacter> DndCharacters { get; set; }
        public DbSet<DndCatalog> DndCatalogs { get; set; }
        public DbSet<Pop3SeenMessage> Pop3SeenMessages { get; set; }
        public DbSet<UserExternalLogin> UserExternalLogins { get; set; }
        public DbSet<RedmineSettings> RedmineSettings { get; set; }
        public DbSet<RedmineSource> RedmineSources { get; set; }
        public DbSet<RedmineStatusMap> RedmineStatusMaps { get; set; }
        public DbSet<RedmineProjectCache> RedmineProjectCaches { get; set; }
        public DbSet<RedmineIssue> RedmineIssues { get; set; }
        public DbSet<RedmineActiveSession> RedmineActiveSessions { get; set; }

        // --- Нормализованные настройки интеграций (Этап 1) ---
        public DbSet<EmailSettings> EmailSettings { get; set; }
        public DbSet<TelegramSettings> TelegramSettings { get; set; }
        public DbSet<TelegramChatAlias> TelegramChatAliases { get; set; }
        public DbSet<WeatherSettings> WeatherSettings { get; set; }
        public DbSet<CryptoWatchlistItem> CryptoWatchlistItems { get; set; }
        public DbSet<FiatSettings> FiatSettings { get; set; }
        public DbSet<FiatTargetCurrency> FiatTargetCurrencies { get; set; }
        public DbSet<WebScraperSettings> WebScraperSettings { get; set; }
        public DbSet<WebScraperTarget> WebScraperTargets { get; set; }
        public DbSet<UserStatusWatchlistItem> UserStatusWatchlistItems { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<Tag>().HasIndex(t => t.Name).IsUnique();

            modelBuilder.Entity<Pop3SeenMessage>()
                .HasIndex(p => new { p.DashboardId, p.MessageUid })
                .IsUnique();

            modelBuilder.Entity<UserExternalLogin>()
                .HasIndex(x => new { x.LoginProvider, x.ProviderKey })
                .IsUnique();

            modelBuilder.Entity<UserExternalLogin>()
                .HasIndex(x => new { x.UserId, x.LoginProvider })
                .IsUnique();

            // --- Недостающие unique-индексы на существующих таблицах ---
            modelBuilder.Entity<DashboardAccess>()
                .HasIndex(a => new { a.DashboardId, a.UserId })
                .IsUnique();

            modelBuilder.Entity<DndCharacter>()
                .HasIndex(c => c.DashboardId)
                .IsUnique();

            modelBuilder.Entity<DndCatalog>()
                .HasIndex(c => c.UserId)
                .IsUnique();

            modelBuilder.Entity<User>()
                .HasIndex(u => u.Username)
                .IsUnique();

            // --- 1:1 настройки интеграций (FK -> Dashboards.Id, Cascade) ---
            modelBuilder.Entity<EmailSettings>()
                .HasIndex(e => e.DashboardId)
                .IsUnique();
            modelBuilder.Entity<EmailSettings>()
                .HasOne(e => e.Dashboard)
                .WithOne(d => d.EmailSettings)
                .HasForeignKey<EmailSettings>(e => e.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<TelegramSettings>()
                .HasIndex(t => t.DashboardId)
                .IsUnique();
            modelBuilder.Entity<TelegramSettings>()
                .HasOne(t => t.Dashboard)
                .WithOne(d => d.TelegramSettings)
                .HasForeignKey<TelegramSettings>(t => t.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WeatherSettings>()
                .HasIndex(w => w.DashboardId)
                .IsUnique();
            modelBuilder.Entity<WeatherSettings>()
                .HasOne(w => w.Dashboard)
                .WithOne(d => d.WeatherSettings)
                .HasForeignKey<WeatherSettings>(w => w.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<FiatSettings>()
                .HasIndex(f => f.DashboardId)
                .IsUnique();
            modelBuilder.Entity<FiatSettings>()
                .HasOne(f => f.Dashboard)
                .WithOne(d => d.FiatSettings)
                .HasForeignKey<FiatSettings>(f => f.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WebScraperSettings>()
                .HasIndex(w => w.DashboardId)
                .IsUnique();
            modelBuilder.Entity<WebScraperSettings>()
                .HasOne(w => w.Dashboard)
                .WithOne(d => d.WebScraperSettings)
                .HasForeignKey<WebScraperSettings>(w => w.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            // --- 1:N дочерние сущности ---
            modelBuilder.Entity<TelegramChatAlias>()
                .HasIndex(a => new { a.TelegramSettingsId, a.OriginalName })
                .IsUnique();
            modelBuilder.Entity<TelegramChatAlias>()
                .HasOne(a => a.TelegramSettings)
                .WithMany(t => t.Aliases)
                .HasForeignKey(a => a.TelegramSettingsId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<CryptoWatchlistItem>()
                .HasIndex(c => new { c.DashboardId, c.CoinId })
                .IsUnique();
            modelBuilder.Entity<CryptoWatchlistItem>()
                .HasOne(c => c.Dashboard)
                .WithMany(d => d.CryptoWatchlistItems)
                .HasForeignKey(c => c.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<FiatTargetCurrency>()
                .HasIndex(t => new { t.FiatSettingsId, t.CurrencyCode })
                .IsUnique();
            modelBuilder.Entity<FiatTargetCurrency>()
                .HasOne(t => t.FiatSettings)
                .WithMany(f => f.Targets)
                .HasForeignKey(t => t.FiatSettingsId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<WebScraperTarget>()
                .HasOne(t => t.WebScraperSettings)
                .WithMany(w => w.Targets)
                .HasForeignKey(t => t.WebScraperSettingsId)
                .OnDelete(DeleteBehavior.Cascade);

            // --- M:N Dashboard <-> User (watchlist статусов команды) ---
            modelBuilder.Entity<UserStatusWatchlistItem>()
                .HasIndex(w => new { w.DashboardId, w.WatchedUserId })
                .IsUnique();
            modelBuilder.Entity<UserStatusWatchlistItem>()
                .HasOne(w => w.Dashboard)
                .WithMany(d => d.UserStatusWatchlistItems)
                .HasForeignKey(w => w.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<UserStatusWatchlistItem>()
                .HasOne(w => w.WatchedUser)
                .WithMany()
                .HasForeignKey(w => w.WatchedUserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RedmineSettings>()
                .HasIndex(r => r.DashboardId)
                .IsUnique();

            modelBuilder.Entity<RedmineSettings>()
                .HasOne(r => r.Dashboard)
                .WithOne(d => d.RedmineSettings)
                .HasForeignKey<RedmineSettings>(r => r.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RedmineSource>()
                .HasOne(s => s.RedmineSettings)
                .WithMany(r => r.Sources)
                .HasForeignKey(s => s.RedmineSettingsId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RedmineStatusMap>()
                .HasIndex(s => new { s.RedmineSettingsId, s.RedmineStatusId })
                .IsUnique();

            modelBuilder.Entity<RedmineStatusMap>()
                .HasOne(s => s.RedmineSettings)
                .WithMany(r => r.StatusMaps)
                .HasForeignKey(s => s.RedmineSettingsId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RedmineProjectCache>()
                .HasIndex(p => new { p.RedmineSettingsId, p.RedmineProjectId })
                .IsUnique();

            modelBuilder.Entity<RedmineProjectCache>()
                .HasOne(p => p.RedmineSettings)
                .WithMany(r => r.Projects)
                .HasForeignKey(p => p.RedmineSettingsId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RedmineIssue>()
                .HasIndex(i => new { i.DashboardId, i.RedmineIssueId })
                .IsUnique();

            modelBuilder.Entity<RedmineIssue>()
                .HasOne(i => i.Dashboard)
                .WithMany(d => d.RedmineIssues)
                .HasForeignKey(i => i.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RedmineActiveSession>()
                .HasIndex(a => new { a.DashboardId, a.UserId })
                .IsUnique();

            modelBuilder.Entity<RedmineActiveSession>()
                .HasOne(a => a.Dashboard)
                .WithMany()
                .HasForeignKey(a => a.DashboardId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RedmineActiveSession>()
                .HasOne(a => a.User)
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}