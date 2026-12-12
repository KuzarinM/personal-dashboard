using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class UserExternalLogin
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        [JsonIgnore]
        public User User { get; set; } = null!;

        public string LoginProvider { get; set; } = "Authentik";
        public string ProviderKey { get; set; } = string.Empty; // OIDC sub
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    }
}