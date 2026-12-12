using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class User
    {
        public int Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? Email { get; set; }
        [JsonIgnore]
        public string PasswordHash { get; set; } = string.Empty;
        public bool IsAdmin { get; set; }

        // --- STATUS FIELDS ---
        public string? StatusText { get; set; }
        public string? StatusEmoji { get; set; }
        public string? StatusMessage { get; set; }
        public string? StatusColor { get; set; }
        public DateTime? LastStatusUpdate { get; set; }

        public List<Dashboard> Dashboards { get; set; } = new();
        public List<UserExternalLogin> ExternalLogins { get; set; } = new();
    }
}