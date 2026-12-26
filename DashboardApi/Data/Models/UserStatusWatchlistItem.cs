using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class UserStatusWatchlistItem
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        public int WatchedUserId { get; set; }

        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;

        [JsonIgnore]
        public User WatchedUser { get; set; } = null!;
    }
}