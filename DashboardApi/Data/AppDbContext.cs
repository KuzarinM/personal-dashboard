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
        }
    }
}