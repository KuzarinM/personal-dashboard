using Newtonsoft.Json;

namespace DashboardApi.Data.Models
{
    public class Pop3SeenMessage
    {
        public int Id { get; set; }
        public int DashboardId { get; set; }
        [JsonIgnore]
        public Dashboard Dashboard { get; set; } = null!;
        public string MessageUid { get; set; } = string.Empty;
        public DateTime SeenAtUtc { get; set; } = DateTime.UtcNow;
    }
}